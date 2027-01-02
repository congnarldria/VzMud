using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Game.Core
{
    public sealed partial class GameWorld
    {
        private void EnsureChestsUnlocked()
        {
            for (var y = 0; y < Map.Height; y++)
            {
                for (var x = 0; x < Map.Width; x++)
                {
                    var tile = Map[x, y];
                    if (tile.Chests == null)
                    {
                        tile.Chests = new List<Chest>();
                    }

                    if (tile.Kind == TileKind.Chest && tile.Chests.Count == 0)
                    {
                        tile.Chests.Add(new Chest { Id = "chest" });
                    }

                    for (var i = 0; i < tile.Chests.Count; i++)
                    {
                        if (!tile.Chests[i].ModifiersRolled)
                        {
                            EffectRuntime.RollChest(_state.Rng, tile.Chests[i]);
                        }
                    }

                    tile.SyncChestFlag();
                }
            }
        }

        private List<Chest> ChestsHere(PlayerState player)
        {
            if (player.Character.Area != AreaKind.Dungeon)
            {
                return _townRiftRooms.TryGetValue(player.Character.TownRoom, out var town)
                    ? town.Tile.Chests
                    : new List<Chest>();
            }

            var tile = Map[player.Character.X, player.Character.Y];
            if (tile.Chests == null)
            {
                tile.Chests = new List<Chest>();
            }

            return tile.Chests;
        }

        private void OpenChest(CommandResult result, PlayerState player, string argument)
        {
            var chests = ChestsHere(player);
            if (chests.Count == 0)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.noChestHere"));
                result.Ok = false;
                return;
            }

            Chest chest;
            if (string.IsNullOrWhiteSpace(argument))
            {
                chest = chests.FirstOrDefault(c => !c.Opened) ?? chests[0];
            }
            else
            {
                var match = TargetResolver.Resolve(chests, TargetResolver.ChestIds, argument, Lang(player));
                if (!match.Success || match.Value == null)
                {
                    result.Add(player.Name, match.Error);
                    result.Ok = false;
                    return;
                }

                chest = match.Value;
            }

            var label = ColorMarkup.Strip(EntityLabel.Chest(chest, Lang(player), 1, 1));
            if (chest.Opened)
            {
                result.Add(player.Name, Loc.F(Lang(player), "ok.chestAlready", label));
                result.Ok = false;
                return;
            }

            if (EffectRuntime.IsLocked(chest))
            {
                result.Add(player.Name, Loc.F(Lang(player), "error.chestLocked", label));
                result.Ok = false;
                return;
            }

            var trap = EffectRuntime.Trap(chest);
            if (trap != null && !chest.TrapSprung)
            {
                chest.TrapSprung = true;
                EffectRuntime.RevealHidden(chest.Modifiers);
                var damage = Math.Max(1, trap.TrapDamage);
                player.Character.Hp = Math.Max(1, player.Character.Hp - damage);
                AfterPlayerDamage(result, player, damage);
                result.Add(player.Name, Loc.F(Lang(player), "ok.chestTrap", label, damage));
            }

            EffectRuntime.RevealHidden(chest.Modifiers);
            var tile = Map[player.Character.X, player.Character.Y];
            LootGenerator.RollChestLoot(_state.Rng, _state.Content, Math.Max(1, tile.Depth), chest);
            chest.Opened = true;
            chest.OpenedAtMs = _state.Clock.NowMs;
            tile.SyncChestFlag();
            result.Add(player.Name, Loc.F(Lang(player), "ok.chest", label), MessageScope.Tile);
            result.Messages[result.Messages.Count - 1].MarkFilterable(player.Name);
            AppendChestContents(result, player, chest);
        }

        private void AppendChestContents(CommandResult result, PlayerState player, Chest chest)
        {
            if (chest.IsEmpty)
            {
                result.Add(player.Name, Loc.F(Lang(player), "examine.chestEmpty", ColorMarkup.Strip(EntityLabel.Chest(chest, Lang(player), 1, 1))));
                return;
            }

            result.Add(player.Name, Loc.F(Lang(player), "look.inChest", ChestLootText(player, chest)));
        }

        private string ChestLootText(PlayerState player, Chest chest)
        {
            var bits = new List<string>();
            if (chest.Gold > 0)
            {
                bits.Add(Loc.F(Lang(player), "look.gold", chest.Gold));
            }

            if (chest.Items.Count > 0)
            {
                bits.Add(EntityLabel.JoinItems(chest.Items, Lang(player)));
            }

            return string.Join(", ", bits);
        }

        private void AppendChests(StringBuilder sb, PlayerState player)
        {
            var chests = ChestsHere(player);
            if (chests.Count == 0)
            {
                return;
            }

            sb.AppendLine(Loc.F(Lang(player), "look.chests", EntityLabel.JoinChests(chests, Lang(player))));
            foreach (var chest in chests)
            {
                if (!chest.Opened || chest.IsEmpty)
                {
                    continue;
                }

                sb.AppendLine(Loc.F(Lang(player), "look.inChest", ChestLootText(player, chest)));
            }
        }

        private string DescribeChest(PlayerState player, Chest chest)
        {
            var label = EntityLabel.Chest(chest, Lang(player), 1, 1);
            var effects = EffectText.DescribeEffectsForChest(chest, Lang(player));
            if (!chest.Opened)
            {
                var closed = Loc.F(Lang(player), "examine.chestClosed", label);
                return string.IsNullOrWhiteSpace(effects) ? closed : closed + "\n" + effects;
            }

            if (chest.IsEmpty)
            {
                return Loc.F(Lang(player), "examine.chestEmpty", label);
            }

            return Loc.F(Lang(player), "examine.chestOpen", label, Loc.F(Lang(player), "look.inChest", ChestLootText(player, chest)));
        }

        private void RefillChestsUnlocked(long now, CommandResult result)
        {
            var waitMs = Math.Max(1, _state.Content.ChestRespawnSeconds) * 1000L;
            for (var y = 0; y < Map.Height; y++)
            {
                for (var x = 0; x < Map.Width; x++)
                {
                    var tile = Map[x, y];
                    if (tile.Chests == null || tile.Chests.Count == 0)
                    {
                        continue;
                    }

                    var refilled = false;
                    for (var i = 0; i < tile.Chests.Count; i++)
                    {
                        var chest = tile.Chests[i];
                        if (!chest.Opened || now < chest.OpenedAtMs + waitMs)
                        {
                            continue;
                        }

                        chest.Opened = false;
                        chest.OpenedAtMs = 0;
                        chest.Gold = 0;
                        chest.Items.Clear();
                        EffectRuntime.RollChest(_state.Rng, chest);
                        refilled = true;
                    }

                    if (refilled)
                    {
                        tile.SyncChestFlag();
                        NotifyTileUnlocked(result, x, y, "ok.chestRefill");
                    }
                }
            }
        }

        private bool TryParseFromContainer(string argument, out string itemPart, out string containerPart)
        {
            itemPart = argument ?? "";
            containerPart = "";
            var text = (argument ?? "").Trim();
            var marker = " from ";
            var at = text.LastIndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (at < 0)
            {
                return false;
            }

            itemPart = text.Substring(0, at).Trim();
            containerPart = text.Substring(at + marker.Length).Trim();
            return containerPart.Length > 0;
        }

        private bool ArgumentNamesChest(PlayerState player, string argument)
        {
            var chests = ChestsHere(player);
            if (chests.Count == 0 || string.IsNullOrWhiteSpace(argument))
            {
                return false;
            }

            string prefix;
            int index;
            TargetResolver.ParseArgument(argument, out prefix, out index);
            return TargetResolver.Collect(chests, TargetResolver.ChestIds, prefix).Count > 0;
        }
    }
}
