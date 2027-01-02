using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Core
{
    public sealed partial class GameWorld
    {
        private long _lastAmbientMs;
        private const string DefaultPrompt = "<HP %h/%H MP %m/%M EXP %x>";

        private void HandlePrompt(CommandResult result, PlayerState player, string argument)
        {
            var lang = Lang(player);
            var arg = (argument ?? "").Trim();
            if (string.IsNullOrEmpty(arg))
            {
                var shown = string.IsNullOrEmpty(player.Character.PromptFormat) ? "(off)" : player.Character.PromptFormat;
                result.Add(player.Name, Loc.F(lang, "ok.promptShow", shown));
                return;
            }

            if (string.Equals(arg, "off", StringComparison.OrdinalIgnoreCase))
            {
                player.Character.PromptFormat = "";
                result.Add(player.Name, Loc.T(lang, "ok.promptOff"));
                return;
            }

            if (string.Equals(arg, "default", StringComparison.OrdinalIgnoreCase))
            {
                player.Character.PromptFormat = DefaultPrompt;
                result.Add(player.Name, Loc.F(lang, "ok.promptSet", DefaultPrompt));
                return;
            }

            player.Character.PromptFormat = arg;
            result.Add(player.Name, Loc.F(lang, "ok.promptSet", arg));
        }

        public string FormatPrompt(string name)
        {
            lock (_state.Sync)
            {
                var player = Find(name);
                if (player == null || !player.Online)
                {
                    return "";
                }

                var fmt = player.Character.PromptFormat;
                if (string.IsNullOrEmpty(fmt))
                {
                    return "";
                }

                var c = player.Character;
                var roomName = c.Area == AreaKind.Town ? TownNameLive(player, c.TownRoom) : $"Dungeon({c.X},{c.Y})";

                var targetPct = "-";
                if (player.BattleId != null && _state.Battles.TryGetValue(player.BattleId, out var battle))
                {
                    var foe = battle.Units.FirstOrDefault(u => u.Alive && u.Side != SideOf(player, battle));
                    if (foe != null && foe.MaxHp > 0)
                    {
                        targetPct = ((int)Math.Round(100.0 * foe.Hp / foe.MaxHp)) + "%";
                    }
                }

                var prompt = fmt
                    .Replace("%h", c.Hp.ToString())
                    .Replace("%H", c.MaxHp.ToString())
                    .Replace("%m", c.Mana.ToString())
                    .Replace("%M", c.MaxMana.ToString())
                    .Replace("%x", c.Exp.ToString())
                    .Replace("%g", c.Gold.ToString())
                    .Replace("%l", c.Level.ToString())
                    .Replace("%r", roomName)
                    .Replace("%t", targetPct);
                if (IsGod(player))
                {
                    // Telnet writes the prompt directly, so render this tag for the player's colour setting.
                    var tag = ColorMarkup.ToAnsi(GodTag(player, Lang(player)), c.ColorEnabled);
                    return player.Name + " " + tag + " " + prompt;
                }

                return prompt;
            }
        }

        private static BattleSide SideOf(PlayerState player, BattleState battle)
        {
            var me = battle.Units.FirstOrDefault(u => string.Equals(u.Id, player.Name, StringComparison.OrdinalIgnoreCase));
            return me != null ? me.Side : BattleSide.Party;
        }

        private void EatFood(CommandResult result, PlayerState player, string argument)
        {
            var lang = Lang(player);
            if (string.IsNullOrWhiteSpace(argument))
            {
                result.Add(player.Name, Loc.T(lang, "error.eatSyntax"));
                result.Ok = false;
                return;
            }

            var item = FindOwned(player, argument);
            if (item == null)
            {
                result.Add(player.Name, Loc.T(lang, "error.noItem"));
                result.Ok = false;
                return;
            }

            var food = EffectCatalog.Foods.Find(item.ShortId) ?? EffectCatalog.Foods.Find(item.Name);
            if (item.Kind != ItemKind.Food && food == null)
            {
                result.Add(player.Name, Loc.T(lang, "error.notFood"));
                result.Ok = false;
                return;
            }

            if (food == null)
            {
                result.Add(player.Name, Loc.T(lang, "error.notFood"));
                result.Ok = false;
                return;
            }

            player.Character.Inventory.Remove(item);
            if (player.Character.Statuses == null)
            {
                player.Character.Statuses = new List<ActiveStatus>();
            }

            var statusId = "food:" + food.Id;
            var expires = _state.Clock.NowMs + Math.Max(1000, food.DurationMs);
            var existing = player.Character.Statuses.FirstOrDefault(s => string.Equals(s.Id, statusId, StringComparison.OrdinalIgnoreCase));
            if (existing != null)
            {
                // Same food refreshes duration, does not stack
                existing.ExpiresAtMs = expires;
                existing.Stacks = 1;
            }
            else
            {
                player.Character.Statuses.Add(new ActiveStatus
                {
                    Id = statusId,
                    Stacks = 1,
                    ExpiresAtMs = expires
                });
            }

            var displayFood = EntityLabel.Format(EntityLabel.BaseName(Loc.IsChinese(lang) ? food.Zh : food.En, EntityLabel.ItemId(item), food.En), EntityLabel.ItemId(item), 1, 1);
            var desc = Loc.IsChinese(lang) ? food.DescriptionZh : food.DescriptionEn;
            result.Add(player.Name, Loc.F(lang, "ok.eat", displayFood, EntityLabel.BaseName(Loc.IsChinese(lang) ? food.Zh : food.En, EntityLabel.ItemId(item), food.En), desc));
        }

        private void TickAmbient(CommandResult result)
        {
            var world = Content.World;
            if (world == null || world.Ambient == null || world.Ambient.Count == 0 || world.AmbientChance <= 0)
            {
                return;
            }

            var now = _state.Clock.NowMs;
            var interval = Math.Max(1000, world.AmbientIntervalMs);
            if (now - _lastAmbientMs < interval)
            {
                return;
            }

            _lastAmbientMs = now;
            foreach (var player in _state.Players.Values)
            {
                if (!player.Online || player.BattleId != null)
                {
                    continue;
                }

                if (_state.Rng.NextDouble() > world.AmbientChance)
                {
                    continue;
                }

                var areaKey = player.Character.Area == AreaKind.Town ? (player.Character.TownRoom == TownRoom.Arena ? "arena" : "town") : "dungeon";

                world.Ambient.TryGetValue(areaKey, out var baseLines);
                var lines = baseLines != null ? new List<BilingualText>(baseLines) : new List<BilingualText>();
                if (player.Character.Area == AreaKind.Town &&
                    world.Ambient.TryGetValue("town:" + TownRoomKey(player.Character.TownRoom), out var localLines) &&
                    localLines != null)
                {
                    lines.AddRange(localLines);
                }

                // Ambient lines about living creatures are only shown while those creatures are present.
                lines.RemoveAll(line => !AmbientCreaturesPresent(player, line));
                if (lines.Count == 0)
                {
                    continue;
                }

                var pick = lines[_state.Rng.Next(lines.Count)];
                var text = Loc.IsChinese(Lang(player)) ? pick.Zh : pick.En;
                if (!string.IsNullOrWhiteSpace(text))
                {
                    result.Add(player.Name, ColorMarkup.Wrap("dim", text));
                    result.Messages[result.Messages.Count - 1].MarkFilterable("");
                }
            }
        }
    }
}
