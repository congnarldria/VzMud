using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Core
{
    public sealed partial class GameWorld
    {
        private void DropItem(CommandResult result, PlayerState player, string argument)
        {
            var match = TargetResolver.Resolve(player.Character.Inventory, TargetResolver.ItemIds, argument, Lang(player));
            if (!match.Success || match.Value == null)
            {
                result.Add(player.Name, string.IsNullOrWhiteSpace(argument) ? Loc.T(Lang(player), "error.needTarget") : match.Error);
                result.Ok = false;
                return;
            }

            var item = match.Value;
            player.Character.Inventory.Remove(item);
            if (player.Character.Weapon == item)
            {
                player.Character.Weapon = null;
            }

            if (player.Character.Armor == item)
            {
                player.Character.Armor = null;
            }

            List<Item> ground;
            int gold;
            TryGround(player, out ground, out gold);
            ground.Add(item);
            result.Add(player.Name, Loc.F(Lang(player), "ok.drop", ColoredItemText(item, Lang(player), true)));
        }

        private void GiveItem(CommandResult result, PlayerState player, string argument)
        {
            string what;
            string who;
            if (!SplitGive(argument, out what, out who))
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.giveSyntax"));
                result.Ok = false;
                return;
            }

            var targetMatch = TargetResolver.Resolve(OnlinePlayers(), TargetResolver.PlayerIds, who, Lang(player));
            if (!targetMatch.Success || targetMatch.Value == null)
            {
                result.Add(player.Name, targetMatch.Error);
                result.Ok = false;
                return;
            }

            var target = targetMatch.Value;
            if (!SamePlace(player, target))
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.notHere"));
                result.Ok = false;
                return;
            }

            int amount;
            var goldToken = what.Trim();
            if (goldToken.EndsWith(" gold", StringComparison.OrdinalIgnoreCase))
            {
                goldToken = goldToken.Substring(0, goldToken.Length - 5).Trim();
            }

            if (int.TryParse(goldToken, out amount) && amount > 0)
            {
                if (player.Character.Gold < amount)
                {
                    result.Add(player.Name, Loc.F(Lang(player), "error.noGold", amount));
                    result.Ok = false;
                    return;
                }

                player.Character.Gold -= amount;
                target.Character.Gold += amount;
                var label = amount + " gold";
                result.Add(player.Name, Loc.F(Lang(player), "ok.give", label, target.Name));
                result.Add(target.Name, Loc.F(Lang(target), "ok.receive", player.Name, label));
                return;
            }

            var itemMatch = TargetResolver.Resolve(player.Character.Inventory, TargetResolver.ItemIds, what, Lang(player));
            if (!itemMatch.Success || itemMatch.Value == null)
            {
                result.Add(player.Name, itemMatch.Error);
                result.Ok = false;
                return;
            }

            var item = itemMatch.Value;
            player.Character.Inventory.Remove(item);
            if (player.Character.Weapon == item) player.Character.Weapon = null;
            if (player.Character.Armor == item) player.Character.Armor = null;
            target.Character.Inventory.Add(item);
            result.Add(player.Name, Loc.F(Lang(player), "ok.give", ColoredItemText(item, Lang(player), true), target.Name));
            result.Add(target.Name, Loc.F(Lang(target), "ok.receive", player.Name, ColoredItemText(item, Lang(target), true)));
        }

        private static bool SplitGive(string argument, out string what, out string who)
        {
            what = "";
            who = "";
            var text = (argument ?? "").Trim();
            var idx = text.LastIndexOf(" to ", StringComparison.OrdinalIgnoreCase);
            var tokenLen = 4;
            if (idx < 0)
            {
                idx = text.LastIndexOf(" 給 ", StringComparison.Ordinal);
                tokenLen = 3;
            }

            if (idx <= 0)
            {
                return false;
            }

            what = text.Substring(0, idx).Trim();
            who = text.Substring(idx + tokenLen).Trim();
            return what.Length > 0 && who.Length > 0;
        }

        private void Wield(CommandResult result, PlayerState player, string argument)
        {
            var match = TargetResolver.Resolve(player.Character.Inventory, TargetResolver.ItemIds, argument, Lang(player));
            if (!match.Success || match.Value == null)
            {
                result.Add(player.Name, match.Error);
                result.Ok = false;
                return;
            }

            if (match.Value.Kind != ItemKind.Weapon)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.notWeapon"));
                result.Ok = false;
                return;
            }

            EffectRuntime.RecomputeItem(match.Value);
            if (RefuseRequirements(result, player, match.Value))
            {
                return;
            }

            if (!TryCombatCooldown(result, player, false))
            {
                return;
            }

            player.Character.Weapon = match.Value;
            SyncBattleGear(player);
            result.Add(player.Name, Loc.F(Lang(player), "ok.wield", ColoredItemText(match.Value, Lang(player))));
        }

        private void Unwield(CommandResult result, PlayerState player)
        {
            if (player.Character.Weapon == null)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.nothingWielded"));
                result.Ok = false;
                return;
            }

            if (!TryCombatCooldown(result, player, false))
            {
                return;
            }

            var name = ColoredItemText(player.Character.Weapon, Lang(player));
            player.Character.Weapon = null;
            SyncBattleGear(player);
            result.Add(player.Name, Loc.F(Lang(player), "ok.unwield", name));
        }

        private void Wear(CommandResult result, PlayerState player, string argument)
        {
            var match = TargetResolver.Resolve(player.Character.Inventory, TargetResolver.ItemIds, argument, Lang(player));
            if (!match.Success || match.Value == null)
            {
                result.Add(player.Name, match.Error);
                result.Ok = false;
                return;
            }

            if (match.Value.Kind != ItemKind.Armor)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.notArmor"));
                result.Ok = false;
                return;
            }

            EffectRuntime.RecomputeItem(match.Value);
            if (RefuseRequirements(result, player, match.Value))
            {
                return;
            }

            if (!TryCombatCooldown(result, player, false))
            {
                return;
            }

            player.Character.Armor = match.Value;
            RefreshGear(player);
            SyncBattleGear(player);
            result.Add(player.Name, Loc.F(Lang(player), "ok.wear", ColoredItemText(match.Value, Lang(player))));
        }

        private void RemoveGear(CommandResult result, PlayerState player, string argument)
        {
            if (string.Equals((argument ?? "").Trim(), "all", StringComparison.OrdinalIgnoreCase))
            {
                if (player.Character.Weapon != null)
                {
                    Unwield(result, player);
                }

                if (player.Character.Armor != null)
                {
                    if (!TryCombatCooldown(result, player, false))
                    {
                        return;
                    }

                    var armorName = ColoredItemText(player.Character.Armor, Lang(player));
                    player.Character.Armor = null;
                    SyncBattleGear(player);
                    result.Add(player.Name, Loc.F(Lang(player), "ok.remove", armorName));
                }

                return;
            }

            if (player.Character.Armor == null)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.nothingWorn"));
                result.Ok = false;
                return;
            }

            if (!string.IsNullOrWhiteSpace(argument))
            {
                var worn = new List<Item> { player.Character.Armor };
                var match = TargetResolver.Resolve(worn, TargetResolver.ItemIds, argument, Lang(player));
                if (!match.Success)
                {
                    result.Add(player.Name, match.Error);
                    result.Ok = false;
                    return;
                }
            }

            var name = ColoredItemText(player.Character.Armor, Lang(player));
            player.Character.Armor = null;
            result.Add(player.Name, Loc.F(Lang(player), "ok.remove", name));
        }

        private void ShopList(CommandResult result, PlayerState player)
        {
            if (!AtShop(player))
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.shopOnly"));
                result.Ok = false;
                return;
            }

            var lang = Lang(player);
            var lines = GetShopOffers(player).Select(o =>
                ColoredItemText(o.Item, lang, true) + "  " + Loc.F(lang, "sell.gold", o.Price)).ToList();
            result.Add(player.Name, Loc.F(lang, "ok.shop", string.Join(Environment.NewLine, lines)));
        }

        private void Tell(CommandResult result, PlayerState player, string argument)
        {
            string who;
            string msg;
            SplitFirst(argument, out who, out msg);
            string indexToken;
            string afterIndex;
            SplitFirst(msg, out indexToken, out afterIndex);
            int index;
            if (int.TryParse(indexToken, out index) && index > 0 && !string.IsNullOrWhiteSpace(afterIndex))
            {
                who = who + " " + index;
                msg = afterIndex;
            }

            if (string.IsNullOrWhiteSpace(who) || string.IsNullOrWhiteSpace(msg))
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.noTell"));
                result.Ok = false;
                return;
            }

            var match = TargetResolver.Resolve(OnlinePlayers(), TargetResolver.PlayerIds, who, Lang(player));
            if (!match.Success || match.Value == null)
            {
                result.Add(player.Name, match.Error);
                result.Ok = false;
                return;
            }

            var target = match.Value;
            target.LastTellFrom = player.Name;
            if (target.IsAfk)
            {
                var afkReply = string.IsNullOrWhiteSpace(target.AfkMessage)
                    ? (Loc.IsChinese(Lang(player)) ? $"{target.Name} 目前掛機中 (AFK)。" : $"{target.Name} is currently AFK.")
                    : (Loc.IsChinese(Lang(player)) ? $"{target.Name} 掛機自動回覆：{target.AfkMessage}" : $"{target.Name} (AFK auto-reply): {target.AfkMessage}");
                result.Add(player.Name, ColorMarkup.Wrap("status.afk", afkReply));
            }
            result.Add(player.Name, Loc.F(Lang(player), "ok.tell", target.Name, msg));
            if (!string.Equals(target.Name, player.Name, StringComparison.OrdinalIgnoreCase))
            {
                result.Add(target.Name, Loc.F(Lang(target), "ok.tellRecv", player.Name, msg));
                result.Messages[result.Messages.Count - 1].MarkFilterable(player.Name, true);
            }
        }

        private void Reply(CommandResult result, PlayerState player, string argument)
        {
            if (string.IsNullOrWhiteSpace(player.LastTellFrom))
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.noReply"));
                result.Ok = false;
                return;
            }

            if (string.IsNullOrWhiteSpace(argument))
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.sayWhat"));
                result.Ok = false;
                return;
            }

            Tell(result, player, player.LastTellFrom + " " + argument.Trim());
        }

        private void Chat(CommandResult result, PlayerState player, string argument)
        {
            if (string.IsNullOrWhiteSpace(argument))
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.sayWhat"));
                result.Ok = false;
                return;
            }

            foreach (var other in OnlinePlayers())
            {
                result.Add(other.Name, Loc.F(Lang(other), "ok.chat", player.Name, argument.Trim()));
                result.Messages[result.Messages.Count - 1].MarkFilterable(player.Name);
            }
        }

        private void Emote(CommandResult result, PlayerState player, string argument)
        {
            if (string.IsNullOrWhiteSpace(argument))
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.sayWhat"));
                result.Ok = false;
                return;
            }

            foreach (var other in OnlinePlayers())
            {
                if (SamePlace(other, player))
                {
                    result.Add(other.Name, Loc.F(Lang(other), "ok.emote", player.Name, argument.Trim()));
                    result.Messages[result.Messages.Count - 1].MarkFilterable(player.Name);
                }
            }
        }

        private void Follow(CommandResult result, PlayerState player, string argument)
        {
            if (string.IsNullOrWhiteSpace(argument))
            {
                if (player.PartyId != null && !IsLeader(player))
                {
                    var party = _state.Parties[player.PartyId];
                    argument = party.LeaderName;
                }
                else if (player.FollowTarget == null)
                {
                    result.Add(player.Name, Loc.T(Lang(player), "error.noFollow"));
                    result.Ok = false;
                    return;
                }
                else
                {
                    player.FollowTarget = null;
                    result.Add(player.Name, Loc.T(Lang(player), "ok.unfollow"));
                    return;
                }
            }

            var match = TargetResolver.Resolve(OnlinePlayers(), TargetResolver.PlayerIds, argument, Lang(player));
            if (!match.Success || match.Value == null)
            {
                result.Add(player.Name, match.Error);
                result.Ok = false;
                return;
            }

            if (string.Equals(match.Value.Name, player.Name, StringComparison.OrdinalIgnoreCase))
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.followSelf"));
                result.Ok = false;
                return;
            }

            player.FollowTarget = match.Value.Name;
            result.Add(player.Name, Loc.F(Lang(player), "ok.follow", match.Value.Name));
        }

        private void HandleAlias(CommandResult result, PlayerState player, string argument)
        {
            player.Character.Aliases = CopyAliases(player.Character.Aliases);

            if (string.IsNullOrWhiteSpace(argument))
            {
                if (player.Character.Aliases.Count == 0)
                {
                    result.Add(player.Name, Loc.T(Lang(player), "ok.aliasEmpty"));
                    return;
                }

                var lines = player.Character.Aliases.Select(kv => kv.Key + " = " + kv.Value);
                result.Add(player.Name, Loc.F(Lang(player), "ok.aliasList", string.Join("\n", lines)));
                return;
            }

            string name;
            string command;
            SplitFirst(argument, out name, out command);
            if (string.Equals(name, "-d", StringComparison.OrdinalIgnoreCase))
            {
                DeleteAlias(result, player, command);
                return;
            }

            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(command))
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.aliasSyntax"));
                result.Ok = false;
                return;
            }

            string loopReason;
            if (AliasWouldLoop(player.Character.Aliases, name, command, out loopReason))
            {
                if (loopReason == "self")
                {
                    result.Add(player.Name, Loc.F(Lang(player), "error.aliasSelf", name));
                }
                else
                {
                    result.Add(player.Name, Loc.F(Lang(player), "error.aliasLoop", name, loopReason));
                }

                result.Ok = false;
                return;
            }

            player.Character.Aliases[name] = command;
            result.Add(player.Name, Loc.F(Lang(player), "ok.aliasSet", name, command));
        }

        private void DeleteAlias(CommandResult result, PlayerState player, string argument)
        {
            string name;
            string extra;
            SplitFirst(argument, out name, out extra);
            if (string.IsNullOrWhiteSpace(name) || !string.IsNullOrWhiteSpace(extra))
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.aliasDeleteSyntax"));
                result.Ok = false;
                return;
            }

            if (!player.Character.Aliases.Remove(name))
            {
                result.Add(player.Name, Loc.F(Lang(player), "error.aliasMissing", name));
                result.Ok = false;
                return;
            }

            result.Add(player.Name, Loc.F(Lang(player), "ok.aliasDeleted", name));
        }

        private void ShowHistory(CommandResult result, PlayerState player)
        {
            if (player.History.Count == 0)
            {
                result.Add(player.Name, Loc.T(Lang(player), "ok.historyEmpty"));
                return;
            }

            result.Add(player.Name, Loc.F(Lang(player), "ok.history", string.Join("\n", player.History)));
        }

        private void SetLang(CommandResult result, PlayerState player, string argument)
        {
            var raw = (argument ?? "").Trim();
            if (raw.Length == 0)
            {
                result.Add(player.Name, Loc.T(Lang(player), "ok.langBad"));
                result.Ok = false;
                return;
            }

            var normalized = Loc.Normalize(raw);
            var lowered = raw.ToLowerInvariant().Replace('_', '-');
            var chinese = lowered == "zh" || lowered == "zh-tw" || lowered == "zh-hant" || lowered == "tw" || lowered == "chinese";
            var english = lowered == "en" || lowered == "english";
            if (!chinese && !english)
            {
                result.Add(player.Name, Loc.T(Lang(player), "ok.langBad"));
                result.Ok = false;
                return;
            }

            player.Character.Lang = chinese ? Loc.Chinese : Loc.English;
            result.Add(player.Name, Loc.F(Lang(player), "ok.lang", player.Character.Lang));
        }

        private void StartOrRefuseCombat(CommandResult result, PlayerState player, string argument)
        {
            if (TryStartNpcBattle(result, player, argument))
            {
                return;
            }

            var inTown = player.Character.Area == AreaKind.Town;
            DungeonTile? tile = null;
            if (player.Character.Area == AreaKind.Dungeon)
            {
                tile = Map[player.Character.X, player.Character.Y];
            }
            else if (inTown && _townRiftRooms.TryGetValue(player.Character.TownRoom, out var town))
            {
                tile = town.Tile;
            }

            if (tile != null)
            {
                if (tile.HasMonsters)
                {
                    if (!string.IsNullOrWhiteSpace(argument))
                    {
                        var match = TargetResolver.Resolve(tile.Monsters, TargetResolver.MonsterIds, argument, Lang(player));
                        if (!match.Success)
                        {
                            result.Add(player.Name, match.Error);
                            result.Ok = false;
                            return;
                        }
                    }

                    if (inTown)
                    {
                        var existing = ActiveTownBattle(player.Character.TownRoom);
                        if (existing != null && !string.IsNullOrEmpty(existing.ProvokedNpcPlacementId))
                        {
                            result.Add(player.Name, Loc.T(Lang(player), "error.someoneFighting"));
                            result.Ok = false;
                            return;
                        }

                        if (existing != null)
                        {
                            JoinBattle(existing, player);
                            result.Add(player.Name, Loc.T(Lang(player), "ok.encounter"));
                            result.Add(player.Name, BattleEngine.Render(existing, Lang(player)));
                        }
                        else
                        {
                            var members = new List<PlayerState> { player };
                            members.AddRange(PartyMembers(player).Where(p =>
                                p.Online && p != player && SamePlace(p, player)));
                            StartMonsterBattle(result, members, tile);
                        }
                    }
                    else
                    {
                        StartMonsterBattle(result, PartyMembers(player).Where(p => p.Online).ToList(), tile);
                    }
                    if (!string.IsNullOrWhiteSpace(argument) && player.BattleId != null && _state.Battles.ContainsKey(player.BattleId))
                    {
                        var battle = _state.Battles[player.BattleId];
                        var unit = battle.FindUnit(player.Name);
                        if (unit != null)
                        {
                            string error;
                            var target = BattleEngine.FindTarget(battle, unit, argument, null, null, Lang(player), out error);
                            if (target != null)
                            {
                                unit.TargetId = target.Id;
                            }
                        }
                    }

                    return;
                }
            }

            result.Add(player.Name, Loc.T(Lang(player), "error.notInBattle"));
            result.Ok = false;
        }

        private void MoveFollowers(CommandResult result, List<PlayerState> moved, int fromX, int fromY, int toX, int toY)
        {
            foreach (var follower in OnlinePlayers())
            {
                if (moved.Any(m => string.Equals(m.Name, follower.Name, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                if (string.IsNullOrEmpty(follower.FollowTarget) || follower.BattleId != null)
                {
                    continue;
                }

                if (!moved.Any(m => string.Equals(m.Name, follower.FollowTarget, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                if (follower.Character.Area != AreaKind.Dungeon || follower.Character.X != fromX || follower.Character.Y != fromY)
                {
                    continue;
                }

                if (CountOnTile(toX, toY) >= DungeonMap.MaxOccupantsPerTile)
                {
                    continue;
                }

                follower.Character.X = toX;
                follower.Character.Y = toY;
                Reveal(follower);
                result.Add(follower.Name, Loc.F(Lang(follower), "ok.follow", follower.FollowTarget));
                AppendLook(result, follower);
            }
        }

        private void MoveTownFollowers(CommandResult result, List<PlayerState> moved, TownRoom next)
        {
            foreach (var follower in OnlinePlayers())
            {
                if (moved.Any(m => string.Equals(m.Name, follower.Name, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                if (string.IsNullOrEmpty(follower.FollowTarget) || follower.Character.Area != AreaKind.Town)
                {
                    continue;
                }

                if (!moved.Any(m => string.Equals(m.Name, follower.FollowTarget, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                RecordBuildingMove(follower.Character, next);
                follower.Character.TownRoom = next;
                SyncMapPosition(follower);
                Reveal(follower);
                result.Add(follower.Name, Loc.F(Lang(follower), "ok.arrived", TownName(follower, next)));
                AppendLook(result, follower);
            }
        }

        private static void SplitFirst(string argument, out string first, out string rest)
        {
            var text = (argument ?? "").Trim();
            var idx = text.IndexOf(' ');
            if (idx < 0)
            {
                first = text;
                rest = "";
                return;
            }

            first = text.Substring(0, idx);
            rest = text.Substring(idx + 1).Trim();
        }

        private void PartyChat(CommandResult result, PlayerState player, string text)
        {
            var lang = Lang(player);
            if (string.IsNullOrWhiteSpace(player.PartyId))
            {
                result.Add(player.Name, Loc.T(lang, "error.noParty"));
                result.Ok = false;
                return;
            }

            var message = (text ?? "").Trim();
            if (string.IsNullOrEmpty(message))
            {
                result.Add(player.Name, Loc.T(lang, "error.sayWhat"));
                result.Ok = false;
                return;
            }

            var formatted = Loc.F(lang, "ok.ptell", player.Name, message);
            result.Add(player.Name, formatted, MessageScope.Self);
            result.Add(player.Name, formatted, MessageScope.Party);
            result.Messages[result.Messages.Count - 1].MarkFilterable(player.Name);
        }
    }
}
