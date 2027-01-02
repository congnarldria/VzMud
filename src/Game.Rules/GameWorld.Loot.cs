using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Game.Core
{
    public sealed partial class GameWorld
    {
        private void TickWorldUnlocked(CommandResult result)
        {
            var now = _state.Clock.NowMs;
            DecayCorpsesUnlocked(now);
            RespawnDueUnlocked(now, result);
            RefillChestsUnlocked(now, result);
            TickNpcFeeding(now);
            foreach (var player in _state.Players.Values)
            {
                if (player.Online)
                {
                    var hp = player.Character.Hp;
                    EffectRuntime.TickStatuses(player.Character.Statuses, now, ref hp, player.Character.MaxHp + player.Character.GearHpBonus);
                    player.Character.Hp = hp;
                    RestoreGod(player);
                    PulseSkills(result, player, "onHeartbeat");
                    if (player.Character.Hp * 100 <= (player.Character.MaxHp + player.Character.GearHpBonus) * 35)
                    {
                        PulseSkills(result, player, "onLowHp");
                    }
                }
            }
        }

        private void LeaveCorpsesUnlocked(DungeonTile tile, IList<MonsterSpawn> fallen)
        {
            var decayMs = Math.Max(1, _state.Content.CorpseDecaySeconds) * 1000L;
            var now = _state.Clock.NowMs;
            for (var i = 0; i < fallen.Count; i++)
            {
                var monster = fallen[i];
                var template = _state.Content.FindTemplate(monster.TemplateId);
                var corpse = new Corpse
                {
                    TemplateId = monster.TemplateId,
                    PlacementId = monster.PlacementId,
                    Name = string.IsNullOrWhiteSpace(monster.Name) ? monster.TemplateId : monster.Name,
                    DecayAtMs = now + decayMs
                };
                LootGenerator.RollMonsterLoot(_state.Rng, _state.Content, template, Math.Max(1, tile.Depth), corpse);
                tile.Corpses.Add(corpse);
                ScheduleRespawnUnlocked(monster, template, now);
            }
        }

        private void ScheduleRespawnUnlocked(MonsterSpawn monster, NpcTemplate? template, long now)
        {
            if (string.IsNullOrWhiteSpace(monster.PlacementId))
            {
                return;
            }

            var seconds = _state.Content.RespawnSecondsFor(template);
            _state.DeadPlacements.Add(monster.PlacementId);
            _state.RespawnAt[monster.PlacementId] = now + seconds * 1000L;
        }

        private void DecayCorpsesUnlocked(long now)
        {
            for (var y = 0; y < Map.Height; y++)
            {
                for (var x = 0; x < Map.Width; x++)
                {
                    var corpses = Map[x, y].Corpses;
                    for (var i = corpses.Count - 1; i >= 0; i--)
                    {
                        if (corpses[i].DecayAtMs > 0 && now >= corpses[i].DecayAtMs)
                        {
                            corpses.RemoveAt(i);
                        }
                    }
                }
            }
        }

        private void RespawnDueUnlocked(long now, CommandResult result)
        {
            foreach (var placementId in _state.RespawnAt.Keys.ToList())
            {
                if (now < _state.RespawnAt[placementId])
                {
                    continue;
                }

                if (PlacementIsPresentUnlocked(placementId))
                {
                    continue;
                }

                NpcPlacement placement;
                if (!_state.LivePlacement.TryGetValue(placementId, out placement))
                {
                    _state.RespawnAt.Remove(placementId);
                    _state.DeadPlacements.Remove(placementId);
                    continue;
                }

                if (!TrySpawnPlacementUnlocked(placement))
                {
                    continue;
                }

                _state.RespawnAt.Remove(placementId);
                _state.DeadPlacements.Remove(placementId);
                NotifyTileUnlocked(result, placement.X, placement.Y, "ok.respawn");
            }
        }

        private bool PlacementIsPresentUnlocked(string placementId)
        {
            for (var y = 0; y < Map.Height; y++)
            {
                for (var x = 0; x < Map.Width; x++)
                {
                    var tile = Map[x, y];
                    if (tile.Monsters.Any(m => string.Equals(m.PlacementId, placementId, StringComparison.OrdinalIgnoreCase)) ||
                        tile.Npcs.Any(m => string.Equals(m.PlacementId, placementId, StringComparison.OrdinalIgnoreCase)))
                    {
                        return true;
                    }
                }
            }

            foreach (var battle in _state.Battles.Values)
            {
                if (battle.Units.Any(u => u.Alive && string.Equals(u.PlacementId, placementId, StringComparison.OrdinalIgnoreCase)))
                {
                    return true;
                }
            }

            return false;
        }

        private bool TrySpawnPlacementUnlocked(NpcPlacement placement)
        {
            var depth = 1;
            if (string.Equals(placement.MapId, MapIds.Dungeon(1), StringComparison.OrdinalIgnoreCase) &&
                Map.InBounds(placement.X, placement.Y))
            {
                depth = Map[placement.X, placement.Y].Depth;
            }

            var spawn = _state.Content.Spawn(placement, depth);
            RollSpawn(spawn);
            var existing = _state.LiveNpcs.FindIndex(n => string.Equals(n.PlacementId, placement.Id, StringComparison.OrdinalIgnoreCase));
            if (existing >= 0)
            {
                _state.LiveNpcs[existing] = spawn;
            }
            else
            {
                _state.LiveNpcs.Add(spawn);
            }

            _state.LivePlacement[placement.Id] = placement;
            if (string.Equals(placement.MapId, MapIds.Dungeon(1), StringComparison.OrdinalIgnoreCase) &&
                Map.InBounds(placement.X, placement.Y) && Map[placement.X, placement.Y].Walkable)
            {
                if (string.Equals(spawn.Kind, "npc", StringComparison.OrdinalIgnoreCase))
                {
                    Map[placement.X, placement.Y].Npcs.Add(spawn);
                }
                else
                {
                    Map[placement.X, placement.Y].Monsters.Add(spawn);
                }

                return true;
            }

            if (string.Equals(placement.MapId, MapIds.Town, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(placement.MapId, MapIds.Arena, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return false;
        }

        private void NotifyTileUnlocked(CommandResult result, int x, int y, string key)
        {
            foreach (var player in _state.Players.Values)
            {
                if (!player.Online || player.Character.Area != AreaKind.Dungeon)
                {
                    continue;
                }

                if (player.Character.X == x && player.Character.Y == y)
                {
                    result.Add(player.Name, Loc.T(Lang(player), key));
                }
            }
        }

        private List<Item> CollectLootItems(PlayerState player)
        {
            var items = new List<Item>();
            List<Item> ground;
            int gold;
            TryGround(player, out ground, out gold);
            items.AddRange(ground);
            if (player.Character.Area == AreaKind.Dungeon)
            {
                foreach (var corpse in Map[player.Character.X, player.Character.Y].Corpses)
                {
                    items.AddRange(corpse.Items);
                }

                foreach (var chest in ChestsHere(player))
                {
                    if (chest.Opened)
                    {
                        items.AddRange(chest.Items);
                    }
                }
            }

            return items;
        }

        private int CollectLootGold(PlayerState player)
        {
            List<Item> ground;
            int gold;
            TryGround(player, out ground, out gold);
            if (player.Character.Area == AreaKind.Dungeon)
            {
                foreach (var corpse in Map[player.Character.X, player.Character.Y].Corpses)
                {
                    gold += corpse.Gold;
                }

                foreach (var chest in ChestsHere(player))
                {
                    if (chest.Opened)
                    {
                        gold += chest.Gold;
                    }
                }
            }

            return gold;
        }

        private void TakeLootGold(PlayerState player)
        {
            SetGroundGold(player, 0);
            if (player.Character.Area == AreaKind.Dungeon)
            {
                foreach (var corpse in Map[player.Character.X, player.Character.Y].Corpses)
                {
                    corpse.Gold = 0;
                }

                foreach (var chest in ChestsHere(player))
                {
                    if (chest.Opened)
                    {
                        chest.Gold = 0;
                    }
                }
            }
        }

        private bool RemoveLootItem(PlayerState player, Item item)
        {
            List<Item> ground;
            int gold;
            TryGround(player, out ground, out gold);
            if (ground.Remove(item))
            {
                return true;
            }

            if (player.Character.Area != AreaKind.Dungeon)
            {
                return false;
            }

            foreach (var corpse in Map[player.Character.X, player.Character.Y].Corpses)
            {
                if (corpse.Items.Remove(item))
                {
                    return true;
                }
            }

            foreach (var chest in ChestsHere(player))
            {
                if (chest.Opened && chest.Items.Remove(item))
                {
                    return true;
                }
            }

            return false;
        }

        private void AppendCorpses(StringBuilder sb, PlayerState player)
        {
            if (player.Character.Area != AreaKind.Dungeon)
            {
                return;
            }

            var corpses = Map[player.Character.X, player.Character.Y].Corpses;
            if (corpses.Count == 0)
            {
                return;
            }

            sb.AppendLine(Loc.F(Lang(player), "look.corpses", EntityLabel.JoinCorpses(corpses, Lang(player))));
            var loot = new List<Item>();
            var gold = 0;
            foreach (var corpse in corpses)
            {
                loot.AddRange(corpse.Items);
                gold += corpse.Gold;
            }

            if (gold <= 0 && loot.Count == 0)
            {
                return;
            }

            var bits = new List<string>();
            if (gold > 0)
            {
                bits.Add(Loc.F(Lang(player), "look.gold", gold));
            }

            if (loot.Count > 0)
            {
                bits.Add(EntityLabel.JoinItems(loot, Lang(player)));
            }

            sb.AppendLine(Loc.F(Lang(player), "look.corpseLoot", string.Join(", ", bits)));
        }

        private void HandleDebug(CommandResult result, PlayerState player, string argument)
        {
            if (!RequireAdmin(result, player))
            {
                return;
            }

            var topic = (argument ?? "").Trim().ToLowerInvariant();
            if (topic != "drops" && topic != "loot")
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.debugSyntax"));
                result.Ok = false;
                return;
            }

            var sb = new StringBuilder();
            sb.AppendLine("Drop tables (admin):");
            foreach (var template in _state.Content.Templates)
            {
                if (!template.IsMonster)
                {
                    continue;
                }

                sb.Append(template.Id).Append(" respawn ").Append(_state.Content.RespawnSecondsFor(template)).Append("s");
                sb.Append(" gold ").Append(template.GoldMin).Append('-').Append(template.GoldMax);
                sb.Append(" @ ").Append(template.GoldChance.ToString("0.##"));
                sb.AppendLine();
                if (template.Drops == null)
                {
                    continue;
                }

                foreach (var drop in template.Drops)
                {
                    sb.Append("  ").Append(drop.ItemId).Append(" chance ").Append(drop.Chance.ToString("0.##"));
                    sb.Append(" x").Append(drop.MinCount).Append('-').Append(drop.MaxCount).AppendLine();
                }
            }

            sb.Append("corpseDecaySeconds ").Append(_state.Content.CorpseDecaySeconds).AppendLine();
            sb.Append("chestRespawnSeconds ").Append(_state.Content.ChestRespawnSeconds);
            var chestWorld = _state.Content.World;
            if (chestWorld != null)
            {
                sb.Append(" chest gold ").Append(chestWorld.ChestGoldMin).Append('-').Append(chestWorld.ChestGoldMax);
                sb.Append(" @ ").Append(chestWorld.ChestGoldChance.ToString("0.##")).AppendLine();
                if (chestWorld.ChestDrops != null)
                {
                    foreach (var drop in chestWorld.ChestDrops)
                    {
                        sb.Append("  ").Append(drop.ItemId).Append(" chance ").Append(drop.Chance.ToString("0.##"));
                        sb.Append(" x").Append(drop.MinCount).Append('-').Append(drop.MaxCount).AppendLine();
                    }
                }
            }

            result.Add(player.Name, sb.ToString().TrimEnd());
        }
    }
}
