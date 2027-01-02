using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Core
{
    public sealed partial class GameWorld
    {
        /// <summary>Cleans entities retained in memory by a rules reload from an older version.</summary>
        private void MigrateLegacySpawnEffectsUnlocked()
        {
            var creatures = new List<MonsterSpawn>(_state.LiveNpcs);
            for (var y = 0; y < Map.Height; y++)
            {
                for (var x = 0; x < Map.Width; x++)
                {
                    var tile = Map[x, y];
                    creatures.AddRange(tile.Monsters);
                    creatures.AddRange(tile.Npcs);
                    MigrateTileItems(tile);
                }
            }

            foreach (var ground in _state.TownGround.Values)
            {
                foreach (var item in ground) MigrateLegacyItem(item);
            }

            var seen = new HashSet<MonsterSpawn>(ReferenceEqualityComparer.Instance);
            foreach (var creature in creatures)
            {
                if (creature == null || !seen.Add(creature) || creature.SpawnRollVersion >= EffectRuntime.CurrentSpawnVersion)
                    continue;

                var oldModifiers = creature.Modifiers ?? new List<AppliedModifier>();
                var oldStatuses = creature.Statuses ?? new List<ActiveStatus>();
                var units = _state.Battles.Values.SelectMany(b => b.Units).Where(u => u.IsMonster &&
                    (ReferenceEquals(u.Modifiers, oldModifiers) || ReferenceEquals(u.Statuses, oldStatuses) ||
                     (!string.IsNullOrEmpty(creature.PlacementId) && u.PlacementId == creature.PlacementId))).ToList();

                var hpRatio = creature.MaxHp > 0 ? (double)creature.Hp / creature.MaxHp : 0;
                var alive = creature.Hp > 0;
                ReverseCreatureModifiers(oldModifiers, ref hpRatio, creature);

                var template = Content.FindTemplate(creature.TemplateId);
                var npc = string.Equals(creature.Kind, "npc", StringComparison.OrdinalIgnoreCase) ||
                          (template != null && !template.IsMonster);
                var preserved = oldStatuses.Where(s => s != null && !IsLegacySpawnStatus(s) && (!EffectRuntime.IsFoodStatus(s) || EffectRuntime.IsEarnedNpcFood(s))).ToList();

                RollSpawn(creature);
                creature.Statuses!.AddRange(preserved.Where(s => !creature.Statuses.Any(n => string.Equals(n.Id, s.Id, StringComparison.OrdinalIgnoreCase))));
                creature.Hp = alive ? Math.Max(1, Math.Min(creature.MaxHp, (int)Math.Round(creature.MaxHp * hpRatio))) : 0;

                // Keep shared lists shared with battle units.
                var newModifiers = creature.Modifiers!.ToList();
                var newStatuses = creature.Statuses.ToList();
                oldModifiers.Clear();
                oldModifiers.AddRange(newModifiers);
                oldStatuses.Clear();
                oldStatuses.AddRange(newStatuses);
                creature.Modifiers = oldModifiers;
                creature.Statuses = oldStatuses;

                foreach (var unit in units)
                {
                    var unitAlive = unit.Hp > 0;
                    var unitRatio = unit.MaxHp > 0 ? (double)unit.Hp / unit.MaxHp : 0;
                    unit.Modifiers = oldModifiers;
                    if (!ReferenceEquals(unit.Statuses, oldStatuses))
                    {
                        var unitEvents = (unit.Statuses ?? new List<ActiveStatus>())
                            .Where(s => s != null && !IsLegacySpawnStatus(s) && (!EffectRuntime.IsFoodStatus(s) || EffectRuntime.IsEarnedNpcFood(s))).ToList();
                        unit.Statuses = new List<ActiveStatus>(npc ? new List<ActiveStatus>() :
                            oldStatuses.Where(IsLegacySpawnStatus));
                        unit.Statuses.AddRange(unitEvents);
                    }
                    unit.MaxHp = creature.MaxHp;
                    unit.Hp = unitAlive ? Math.Max(1, Math.Min(unit.MaxHp, (int)Math.Round(unit.MaxHp * unitRatio))) : 0;
                    unit.Atk = creature.Atk;
                    unit.Def = creature.Def;
                    unit.SpawnRollVersion = EffectRuntime.CurrentSpawnVersion;
                }
            }

            foreach (var battle in _state.Battles.Values)
            {
                foreach (var unit in battle.Units)
                {
                    if (!unit.IsMonster) continue;
                    unit.Statuses?.RemoveAll(s => EffectRuntime.IsFoodStatus(s) && !EffectRuntime.IsEarnedNpcFood(s));
                }
            }

        }

        private static bool IsLegacySpawnStatus(ActiveStatus status)
        {
            if (EffectRuntime.IsFoodStatus(status)) return !EffectRuntime.IsEarnedNpcFood(status);
            if (status.ExpiresAtMs > 0) return false;
            var def = EffectCatalog.Enchantments.FindStatus(status.Id);
            return def != null && def.Innate;
        }

        private static void ReverseCreatureModifiers(List<AppliedModifier> modifiers, ref double hpRatio, MonsterSpawn creature)
        {
            double hp = 1, atk = 1, def = 1;
            foreach (var applied in modifiers)
            {
                var d = EffectCatalog.Modifiers.Find(applied.Id);
                if (d == null) continue;
                if (d.HpMul > 0) hp *= d.HpMul;
                if (d.AtkMul > 0) atk *= d.AtkMul;
                if (d.DefMul > 0) def *= d.DefMul;
            }
            creature.MaxHp = Math.Max(1, (int)Math.Round(creature.MaxHp / hp));
            creature.Atk = Math.Max(1, (int)Math.Round(creature.Atk / atk));
            creature.Def = Math.Max(0, (int)Math.Round(creature.Def / def));
        }

        private void MigrateTileItems(DungeonTile tile)
        {
            if (tile.GroundItems != null)
                foreach (var item in tile.GroundItems) MigrateLegacyItem(item);
            if (tile.Corpses != null)
            {
                foreach (var corpse in tile.Corpses)
                {
                    var template = Content.FindTemplate(corpse.TemplateId);
                    if (template != null && !template.IsMonster && corpse.Modifiers != null) corpse.Modifiers.Clear();
                    if (corpse.Items != null)
                        foreach (var item in corpse.Items) MigrateLegacyItem(item);
                }
            }
            if (tile.Chests != null)
            {
                foreach (var chest in tile.Chests)
                {
                    if (chest.Items != null)
                        foreach (var item in chest.Items) MigrateLegacyItem(item);
                    if (!chest.ModifiersRolled || chest.SpawnRollVersion >= EffectRuntime.CurrentSpawnVersion) continue;
                    if (chest.Opened)
                    {
                        chest.Modifiers = new List<AppliedModifier>();
                        chest.SpawnRollVersion = EffectRuntime.CurrentSpawnVersion;
                    }
                    else
                    {
                        var unlocked = chest.Unlocked;
                        var oldLocked = chest.Modifiers != null && chest.Modifiers.Any(m => EffectCatalog.Modifiers.Find(m.Id)?.Locked == true);
                        var sprung = chest.TrapSprung;
                        EffectRuntime.RollChest(_state.Rng, chest);
                        if (oldLocked && unlocked && EffectRuntime.IsLocked(chest))
                        {
                            chest.Modifiers!.RemoveAll(m => EffectCatalog.Modifiers.Find(m.Id)?.Locked == true);
                            chest.Unlocked = true;
                        }
                        if (sprung && chest.Modifiers != null && chest.Modifiers.Count > 0) chest.TrapSprung = true;
                    }
                }
            }
        }

        private static Random LegacyItemRandom(Item item)
        {
            unchecked
            {
                var seed = 17;
                foreach (var ch in item.Id ?? "") seed = seed * 31 + ch;
                return new Random(seed & int.MaxValue);
            }
        }

        private static void MigrateLegacyItem(Item? item)
        {
            if (item == null || item.SpawnRollVersion >= EffectRuntime.CurrentSpawnVersion) return;
            item.SpawnRollVersion = EffectRuntime.CurrentSpawnVersion;
            if (!item.EffectsRolled) return;

            // Preserve items the player has worked on or that acquired unusual properties.
            if (item.UpgradeLevel > 0 || item.Anomaly || item.QuirkyProperty != null ||
                (item.Sockets != null && item.Sockets.Any(s => !string.IsNullOrEmpty(s))))
                return;

            var rng = LegacyItemRandom(item);
            item.SpawnRollVersion = 0;
            item.EffectsRolled = false;
            item.Modifiers = new List<AppliedModifier>();
            item.Enchantments = new List<AppliedEnchantment>();
            item.QualityId = "";
            item.SocketCount = 0;
            EffectRuntime.FinishItem(rng, item);
            item.SpawnRollVersion = EffectRuntime.CurrentSpawnVersion;
            item.EffectsRolled = true;
        }
    }
}
