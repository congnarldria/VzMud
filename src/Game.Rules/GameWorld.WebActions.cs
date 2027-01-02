using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Core
{
    public sealed partial class GameWorld
    {
        public CommandResult ExecuteWebEntity(string name, string reference, string action, string choice, string input)
        {
            lock (_state.Sync)
            {
                var result = new CommandResult();
                var p = Find(name);
                if (p == null || !p.Online)
                {
                    result.Ok = false;
                    result.Add(name, Loc.T("en", "login.notInWorld"));
                    return result;
                }
                SyncBattleHp(p);
                var zh = Loc.IsChinese(Lang(p));
                var nodes = CollectWebNodes(p, true);
                var node = nodes.FirstOrDefault(n => n.View.Ref == reference);
                var selected = node?.View.Actions.FirstOrDefault(a => a.Id == action);
                if (node == null || selected == null)
                    return WebUnavailable(p);
                if (selected.Choices.Count > 0)
                {
                    selected = selected.Choices.FirstOrDefault(a => a.Id == choice);
                    if (selected == null) return WebUnavailable(p);
                }
                var command = selected.Command;
                if (string.IsNullOrWhiteSpace(command)) return WebUnavailable(p);

                if (selected.Input.Length > 0)
                {
                    input = (input ?? "").Trim();
                    if (input.Length == 0 || input.Length > 1000 || input.IndexOfAny(new[] { '\r', '\n' }) >= 0)
                    {
                        result.Ok = false;
                        result.Add(p.Name, zh ? "請輸入有效的內容。" : "Enter valid text.");
                        return result;
                    }
                    if (selected.Input == "gold")
                    {
                        if (!int.TryParse(input, out var amount) || amount <= 0 || amount > p.Character.Gold)
                        {
                            result.Ok = false;
                            result.Add(p.Name, zh ? "金幣數量無效。" : "Invalid amount of gold.");
                            return result;
                        }
                        command = command.Replace("{input}", amount + " gold");
                    }
                    else command = command + " " + input;
                }

                if (action == "feed" && node.Source is MonsterSpawn feedNpc)
                {
                    Item? offered = null;
                    if (!string.IsNullOrEmpty(choice) && choice.StartsWith("feed:", StringComparison.Ordinal))
                    {
                        var itemRef = choice.Substring(5);
                        offered = p.Character.Inventory.FirstOrDefault(i => WebRef(i) == itemRef);
                        if (offered == null) return WebUnavailable(p);
                    }
                    var oldFeed = PinnedFeeding;
                    PinnedFeeding = Tuple.Create(feedNpc, offered);
                    try
                    {
                        Dispatch(result, p, CommandParser.Parse(command));
                    }
                    finally
                    {
                        PinnedFeeding = oldFeed;
                    }
                    result.ExecutedCommand = command;
                    return result;
                }

                var pins = new List<TargetResolver.Pin>();
                void Pin(string argument, WebNode? n)
                {
                    if (n == null || string.IsNullOrWhiteSpace(argument)) return;
                    var pin = new TargetResolver.Pin { Argument = argument.Trim() };
                    if (n.Source != null) pin.Objects.Add(n.Source);
                    if (n.Unit != null) pin.Objects.Add(n.Unit);
                    pin.Creature = n.Source as MonsterSpawn;
                    pins.Add(pin);
                }

                var isChoice = !string.IsNullOrEmpty(choice);
                if (action == "tell" || action == "give" && node.View.Type == "player")
                {
                    var player = (PlayerState)node.Source!;
                    if (action == "tell")
                    {
                        var parts = command.Substring(5);
                        var cut = parts.IndexOf(' ');
                        var body = cut >= 0 ? parts.Substring(cut + 1) : "";
                        // Tell treats a leading numeric word as an optional legacy index.
                        // Resolve the player first and deliver directly when necessary.
                        var exact = player.Name;
                        var online = OnlinePlayers();
                        var target = WebTarget(online, player, exact, TargetResolver.PlayerIds);
                        if (!RegexStartsWithNumber(body))
                        {
                            command = "tell " + target + " " + body;
                            Pin(target, node);
                        }
                        else
                        {
                            TouchPlayerActivity(result, p, ActionType.Tell);
                            DirectWebTell(result, p, player, body);
                            result.ExecutedCommand = "tell " + player.Name + " " + body;
                            return result;
                        }
                    }
                    else
                    {
                        var marker = command.LastIndexOf(" to ", StringComparison.OrdinalIgnoreCase);
                        if (marker >= 0) Pin(command.Substring(marker + 4), node);
                        if (choice.StartsWith("give:", StringComparison.Ordinal))
                        {
                            var itemRef = choice.Substring(5);
                            var itemNode = nodes.FirstOrDefault(n => n.View.Ref == itemRef);
                            if (marker >= 5 && itemNode != null)
                            {
                                var itemArg = command.Substring(5, marker - 5);
                                if (!pins.Any(x => string.Equals(x.Argument, itemArg, StringComparison.OrdinalIgnoreCase)))
                                    Pin(itemArg, itemNode);
                            }
                        }
                    }
                }
                else if (action == "buy" && isChoice && node.View.Type == "npc")
                {
                    var offerId = choice.Substring(4);
                    var offer = GetShopOffers(p).FirstOrDefault(o => o.Id == offerId);
                    var offerNode = offer == null ? null : nodes.FirstOrDefault(n => ReferenceEquals(n.Source, offer.Item) && n.Where == "shop");
                    Pin(command.Substring(4), offerNode);
                }
                else if (node.View.Type == "chest" || node.View.Type == "corpse")
                {
                    Pin(selected.Target, node);
                }
                else if (action == "get" && (node.Chest != null || node.Corpse != null))
                {
                    Pin(selected.Target, node);
                    var marker = command.LastIndexOf(" from ", StringComparison.OrdinalIgnoreCase);
                    if (marker >= 0)
                    {
                        var containerArg = command.Substring(marker + 6);
                        var container = nodes.FirstOrDefault(n =>
                            (node.Chest != null && ReferenceEquals(n.Source, node.Chest)) ||
                            (node.Corpse != null && ReferenceEquals(n.Source, node.Corpse)));
                        if (!pins.Any(x => string.Equals(x.Argument, containerArg, StringComparison.OrdinalIgnoreCase)))
                            Pin(containerArg, container);
                    }
                }
                else if (!isChoice && !(action == "read" && node.Source is Item rs && rs.ShortId == "town-return-scroll"))
                {
                    Pin(selected.Target, node);
                }

                // Equipped gear can be outside the inventory list used by the normal look command.
                if (action == "look" && node.Where == "equipped" && node.Source is Item worn)
                {
                    var description = CleanDescription(itemDescription(worn, p));
                    result.Add(p.Name, description);
                    TouchPlayerActivity(result, p, ActionType.Look);
                    return result;
                }

                var previous = TargetResolver.CurrentPins;
                TargetResolver.CurrentPins = pins;
                try
                {
                    var parsed = CommandParser.Parse(command);
                    Dispatch(result, p, parsed);
                }
                finally
                {
                    TargetResolver.CurrentPins = previous;
                }

                if (node.Where == "ground" && node.Source is Item picked &&
                    (action == "eat" || action == "use" || action == "equip") &&
                    result.Ok && p.Character.Inventory.Contains(picked))
                {
                    var current = CollectWebNodes(p, true).FirstOrDefault(n => ReferenceEquals(n.Source, picked));
                    var next = current?.View.Actions.FirstOrDefault(a => a.Id == action);
                    if (current != null && next != null)
                    {
                        var follow = ExecuteWebEntity(name, current.View.Ref, action, "", "");
                        result.Messages.AddRange(follow.Messages);
                        result.Ok = follow.Ok;
                    }
                }

                if (action == "sell" || (isChoice && choice.StartsWith("sell:", StringComparison.Ordinal)))
                {
                    if (!string.IsNullOrEmpty(selected.Confirm) && result.Ok &&
                        _pendingSales.TryGetValue(p.Name, out var pending) &&
                        command == "sell #" + pending.Item.Id)
                    {
                        var confirmed = new CommandResult();
                        Dispatch(confirmed, p, CommandParser.Parse("sell confirm #" + pending.Item.Id));
                        result.Messages.AddRange(confirmed.Messages);
                        result.Ok = confirmed.Ok;
                    }
                }

                if (action == "kill" && result.Ok && p.BattleId != null && _state.Battles.TryGetValue(p.BattleId, out var battle))
                {
                    var me = battle.FindUnit(p.Name);
                    if (me != null)
                    {
                        var foes = BattleEngine.LivingFoes(battle, me);
                        BattleUnit? target = node.Unit;
                        if (target == null && node.Source is MonsterSpawn creature)
                        {
                            if (!string.IsNullOrEmpty(creature.PlacementId))
                                target = foes.FirstOrDefault(u => u.PlacementId == creature.PlacementId && u.TemplateId == creature.TemplateId);
                            if (target == null)
                            {
                                var matches = foes.Where(u => u.TemplateId == creature.TemplateId).ToList();
                                if (node.Index >= 1 && node.Index <= matches.Count) target = matches[node.Index - 1];
                            }
                        }
                        if (target != null && foes.Contains(target)) me.TargetId = target.Id;
                    }
                }

                if (action == "tell" && node.Source is PlayerState told)
                    result.ExecutedCommand = "tell " + told.Name + " " + input.Trim();
                else
                    result.ExecutedCommand = command;
                return result;
            }
        }

        private static bool RegexStartsWithNumber(string body)
        {
            var first = body.Split(' ')[0];
            return int.TryParse(first, out _);
        }

        private string itemDescription(Item item, PlayerState p)
        {
            var lang = Lang(p);
            var text = ColoredItemText(item, lang, true);
            var effects = EffectText.DescribeEffects(item, lang, p.Character);
            return string.IsNullOrWhiteSpace(effects) ? text : text + "\n" + effects;
        }

        private static string CleanDescription(string text) => text;

        private static CommandResult WebUnavailable(PlayerState p)
        {
            var r = new CommandResult { Ok = false };
            r.Add(p.Name, Loc.IsChinese(Lang(p))
                ? "這個目標或動作目前已無法使用。"
                : "That target or action is no longer available.");
            return r;
        }

        private void DirectWebTell(CommandResult result, PlayerState p, PlayerState target, string body)
        {
            target.LastTellFrom = p.Name;
            if (target.IsAfk)
            {
                var reply = Loc.IsChinese(Lang(p))
                    ? target.Name + " 暫時離開。"
                    : target.Name + " (AFK): " + target.AfkMessage;
                result.Add(p.Name, reply);
            }
            result.Add(p.Name, Loc.F(Lang(p), "ok.tell", target.Name, body));
            if (!ReferenceEquals(p, target))
            {
                // Use the same localization key as the normal tell handler below.
                result.Add(target.Name, Loc.F(Lang(target), "ok.tellRecv", p.Name, body));
                result.Messages[result.Messages.Count - 1].MarkFilterable(p.Name, true);
            }
        }

        private void HandleConsider(CommandResult result, PlayerState p, string argument)
        {
            var lang = Lang(p);
            var zh = Loc.IsChinese(lang);
            var nodes = CollectWebNodes(p, false);
            var creatures = nodes.Where(n => n.Source is MonsterSpawn || n.Source is BattleUnit)
                .Where(n => n.View.Type == "monster" || n.View.Type == "npc").ToList();
            WebNode? chosen = null;
            if (TargetResolver.CurrentPins != null)
            {
                var pin = TargetResolver.CurrentPins.FirstOrDefault(x => string.Equals(x.Argument, (argument ?? "").Trim(), StringComparison.OrdinalIgnoreCase));
                if (pin != null)
                    chosen = creatures.FirstOrDefault(n => n.Source != null && pin.Objects.Contains(n.Source));
            }
            if (chosen == null)
            {
                var monsters = creatures.Where(n => n.View.Type == "monster").ToList();
                chosen = ResolveWebNode(monsters.Count > 0 ? monsters : creatures, argument, lang);
                if (chosen == null) chosen = ResolveWebNode(creatures, argument, lang);
            }
            if (chosen == null)
            {
                result.Ok = false;
                result.Add(p.Name, Loc.F(lang, "error.noMatch", argument ?? ""));
                return;
            }
            if (chosen.View.Type == "npc")
            {
                result.Add(p.Name, chosen.View.Name + (zh ? " 看起來深不可測。" : " is difficult to size up."));
                return;
            }
            MonsterSpawn? m = chosen.Source as MonsterSpawn;
            var c = p.Character;
            var level = m != null ? (m.Level > 0 ? m.Level : Math.Max(1, m.Depth)) : 1;
            if (m != null && m.Level <= 0)
            {
                var t = Content.FindTemplate(m.TemplateId);
                if (t != null && t.Level > 0) level = t.Level;
            }
            var attack = m?.Atk ?? chosen.Unit?.Atk ?? 0;
            var hp = chosen.Unit?.Hp ?? m?.Hp ?? 0;
            string assessment;
            if (m != null && OutmatchedRules.IsOutmatched(Outmatched, c.Level, c.Level, c.TotalAtk, level, level, m.Def))
                assessment = zh ? "你遠不是它的對手。" : "This opponent is far beyond you.";
            else if (attack >= Math.Max(1, c.Hp) / 2.0 + c.TotalDef || hp > Math.Max(1, c.Hp + c.GearHpBonus) * 2)
                assessment = zh ? "這是一場危險的戰鬥。" : "This would be a dangerous fight.";
            else if (attack > c.TotalDef && hp >= c.Hp)
                assessment = zh ? "這是一場勢均力敵的戰鬥。" : "This would be an even fight.";
            else
                assessment = zh ? "你應該能輕鬆獲勝。" : "You should be able to win easily.";
            var label = m != null ? EntityLabel.Creature(m, lang, 1, 1) : chosen.View.Name;
            result.Add(p.Name, label + (zh ? "：" : ": ") + assessment);
        }

        private WebNode? ResolveWebNode(List<WebNode> nodes, string argument, string lang)
        {
            var match = TargetResolver.Resolve(nodes, n =>
                n.Source is MonsterSpawn m ? TargetResolver.MonsterIds(m) :
                n.Source is BattleUnit u ? TargetResolver.UnitIds(u) : new[] { n.Id }, argument, lang);
            return match.Success ? match.Value : null;
        }

        private void HandleTrackCreature(CommandResult result, PlayerState p, string argument)
        {
            if (string.IsNullOrWhiteSpace(argument) || Directions.TryParse(argument.Trim(), out _))
            {
                HandleTracks(result, p, argument);
                return;
            }
            var lang = Lang(p);
            var nodes = CollectWebNodes(p, false).Where(n => n.View.Type == "monster").ToList();
            WebNode? chosen = null;
            var pins = TargetResolver.CurrentPins;
            var pin = pins?.FirstOrDefault(x => string.Equals(x.Argument, argument.Trim(), StringComparison.OrdinalIgnoreCase));
            if (pin != null) chosen = nodes.FirstOrDefault(n => n.Source != null && pin.Objects.Contains(n.Source));
            if (chosen == null) chosen = ResolveWebNode(nodes, argument, lang);
            if (chosen == null)
            {
                result.Ok = false;
                result.Add(p.Name, Loc.F(lang, "error.noMatch", argument));
                return;
            }
            var label = chosen.Source is MonsterSpawn m ? EntityLabel.Creature(m, lang, 1, 1) : chosen.View.Name;
            var before = result.Messages.Count;
            TargetResolver.CurrentPins = null;
            try
            {
                HandleTracks(result, p, "");
            }
            finally
            {
                TargetResolver.CurrentPins = pins;
            }
            result.Messages.Insert(before, new GameMessage
            {
                ActorName = p.Name,
                Text = Loc.IsChinese(lang) ? "你在附近尋找 " + label + " 的痕跡。" : "You look around for tracks left by " + label + "."
            });
        }

        private Corpse? ResolveCorpseContainer(PlayerState p, string argument)
        {
            if (p.Character.Area != AreaKind.Dungeon || string.IsNullOrWhiteSpace(argument)) return null;
            TargetResolver.ParseArgument(argument, out var prefix, out _);
            var chests = ChestsHere(p);
            if (chests.Any(c => string.Equals(c.Id, prefix, StringComparison.OrdinalIgnoreCase))) return null;
            if (!string.Equals(prefix, "corpse", StringComparison.OrdinalIgnoreCase) &&
                !prefix.EndsWith("-corpse", StringComparison.OrdinalIgnoreCase))
            {
                // Keep existing chest targeting before accepting English words of a corpse name.
                if (string.IsNullOrWhiteSpace(prefix) ||
                    TargetResolver.Collect(chests, TargetResolver.ChestIds, prefix).Count > 0)
                    return null;
                if (!TargetResolver.IsEnglishId(prefix)) return null;
            }
            var corpses = Map[p.Character.X, p.Character.Y].Corpses;
            if (corpses == null) return null;
            var match = TargetResolver.Resolve(corpses, TargetResolver.CorpseIds, argument, Lang(p));
            return match.Success ? match.Value : null;
        }

        private bool TryWebOrCorpseCommand(CommandResult result, PlayerState p, ActionCommand command)
        {
            if (command.Type == ActionType.Search)
            {
                var corpse = ResolveCorpseContainer(p, command.Argument);
                if (corpse == null) return false;
                result.Add(p.Name, DescribeCorpseContents(p, corpse));
                return true;
            }
            if (command.Type == ActionType.Pickup &&
                TryParseFromContainer(command.Argument, out var itemPart, out var containerPart))
            {
                var corpse = ResolveCorpseContainer(p, containerPart);
                if (corpse == null) return false;
                var lang = Lang(p);
                var all = string.IsNullOrWhiteSpace(itemPart) || string.Equals(itemPart.Trim(), "all", StringComparison.OrdinalIgnoreCase);
                var goldOnly = string.Equals(itemPart.Trim(), "gold", StringComparison.OrdinalIgnoreCase);
                if (corpse.Items.Count == 0 && corpse.Gold <= 0)
                {
                    result.Ok = false;
                    result.Add(p.Name, Loc.T(lang, "error.nothingGround"));
                    return true;
                }
                if ((all || goldOnly) && corpse.Gold > 0)
                {
                    p.Character.Gold += corpse.Gold;
                    result.Add(p.Name, Loc.F(lang, "ok.gold", corpse.Gold));
                    corpse.Gold = 0;
                }
                if (goldOnly) return true;
                List<Item> take;
                if (all) take = corpse.Items.ToList();
                else
                {
                    var match = TargetResolver.Resolve(corpse.Items, TargetResolver.ItemIds, itemPart, lang);
                    if (!match.Success || match.Value == null)
                    {
                        result.Ok = false;
                        result.Add(p.Name, match.Error);
                        return true;
                    }
                    take = new List<Item> { match.Value };
                }
                foreach (var item in take)
                {
                    corpse.Items.Remove(item);
                    EffectRuntime.RecomputeItem(item);
                    p.Character.Inventory.Add(item);
                    result.Add(p.Name, Loc.F(lang, "ok.item", ColoredItemText(item, lang, true)));
                }
                return true;
            }
            return false;
        }

        private string DescribeCorpseContents(PlayerState p, Corpse corpse)
        {
            var lang = Lang(p);
            var bits = new List<string>();
            if (corpse.Gold > 0) bits.Add(Loc.F(lang, "look.gold", corpse.Gold));
            if (corpse.Items.Count > 0) bits.Add(EntityLabel.JoinItems(corpse.Items, lang));
            var body = EntityLabel.Corpse(corpse, lang, 1, 1);
            if (bits.Count == 0)
                return body + (Loc.IsChinese(lang) ? "：上面沒有東西。" : ": there is nothing on it.");
            return body + (Loc.IsChinese(lang) ? "：" : ": ") + string.Join(", ", bits);
        }
    }
}
