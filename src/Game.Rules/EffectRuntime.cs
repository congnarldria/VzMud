using System;
using System.Collections.Generic;
using System.Text;

namespace Game.Core
{
    /// <summary>Rolls modifiers, enchantments, and statuses, and applies their combat effects.</summary>
    public static class EffectRuntime
    {
        public static void RollCreature(Random rng, MonsterSpawn spawn)
        {
            if (rng == null || spawn == null)
            {
                return;
            }

            spawn.SpawnRollVersion = CurrentSpawnVersion;
            if (string.Equals(spawn.Kind, "npc", StringComparison.OrdinalIgnoreCase))
            {
                spawn.Modifiers = new List<AppliedModifier>();
                spawn.Statuses = new List<ActiveStatus>();
                return;
            }

            spawn.Modifiers = RollModifiers(rng, "creature", EffectCatalog.Modifiers.MaxCreature, EffectCatalog.Modifiers.CreatureNoneChance);
            ApplyCreatureStats(spawn);
            spawn.Statuses = RollInnateStatuses(rng, spawn);
        }

        public const int CurrentSpawnVersion = 1;

        public static bool IsEarnedNpcFood(ActiveStatus? status)
        {
            return status != null && status.EarnedFromFeeding && status.ExpiresAtMs > 0 && IsFoodStatus(status);
        }

        public static bool IsFoodStatus(ActiveStatus? status)
        {
            return status != null && status.Id != null && status.Id.StartsWith("food:", StringComparison.OrdinalIgnoreCase);
        }

        public static void RollChest(Random rng, Chest chest)
        {
            if (rng == null || chest == null)
            {
                return;
            }

            chest.SpawnRollVersion = CurrentSpawnVersion;
            chest.Modifiers = RollModifiers(rng, "chest", EffectCatalog.Modifiers.MaxChest, EffectCatalog.Modifiers.ChestNoneChance);
            chest.ModifiersRolled = true;
            chest.Unlocked = !IsLocked(chest);
            chest.TrapSprung = false;
        }

        public static void FinishItem(Random rng, Item item)
        {
            if (item == null)
            {
                return;
            }

            StoreBases(item);
            if (rng != null && !item.EffectsRolled)
            {
                item.SpawnRollVersion = CurrentSpawnVersion;
                if (!string.IsNullOrWhiteSpace(item.ScrollKind))
                {
                    if (string.IsNullOrWhiteSpace(item.QualityId))
                    {
                        item.QualityId = RollQuality(rng, true);
                    }

                    item.EffectsRolled = true;
                }
                else if (CanRoll(item))
                {
                    item.Modifiers = RollModifiers(rng, "item", EffectCatalog.Modifiers.MaxItem, EffectCatalog.Modifiers.ItemNoneChance);
                    if (item.Kind == ItemKind.Weapon || item.Kind == ItemKind.Armor)
                    {
                        item.QualityId = RollQuality(rng, true);
                        RollSockets(rng, item);
                    }

                    item.Enchantments = RollEnchantments(rng, item);
                    item.EffectsRolled = true;
                }
            }

            RecomputeItem(item);
        }

        public static void StoreBases(Item item)
        {
            if (item == null || item.BasesStored)
            {
                return;
            }

            item.BaseAtkBonus = item.AtkBonus;
            item.BaseDefBonus = item.DefBonus;
            item.BaseHealAmount = item.HealAmount;
            item.BasesStored = true;
        }

        public static void RecomputeItem(Item item)
        {
            if (item == null)
            {
                return;
            }

            StoreBases(item);
            item.AtkBonus = item.BaseAtkBonus;
            item.DefBonus = item.BaseDefBonus;
            item.HealAmount = item.BaseHealAmount;
            item.ValueMul = 1;
            item.DurabilityMul = 1;
            ApplyModifierStats(item);
            LootGenerator.ClampToDepth(item);
            ApplyQualityStats(item);
            ApplyEnchantmentStats(item);
            ApplyGemStats(item);
            ApplyUpgradeStats(item);
            item.Warped = false;
            if (!item.Anomaly && item.Skills != null)
            {
                item.Skills.Clear();
            }

            CharacterStats.AssignRequirements(item);
            item.AtkBonus = UpgradeCatalog.ClampStat(item.AtkBonus);
            item.DefBonus = UpgradeCatalog.ClampStat(item.DefBonus);
            item.HealAmount = item.Kind == ItemKind.Potion ? Math.Max(1, UpgradeCatalog.ClampStat(item.HealAmount)) : 0;
            if (item.Kind != ItemKind.Weapon)
            {
                item.AtkBonus = item.Kind == ItemKind.Armor ? 0 : item.AtkBonus;
            }

            if (item.Kind != ItemKind.Armor)
            {
                item.DefBonus = item.Kind == ItemKind.Weapon ? 0 : item.DefBonus;
            }

            if (item.Kind == ItemKind.Misc)
            {
                item.AtkBonus = 0;
                item.DefBonus = 0;
                item.HealAmount = 0;
            }
        }

        public static Item MakeGem(Random rng, string gemId)
        {
            var gem = EffectCatalog.Gems.FindGem(gemId) ?? EffectCatalog.Gems.Gems[0];
            var tier = PickTier(rng);
            var tierName = string.IsNullOrWhiteSpace(tier.Name) ? gem.Name : tier.Name + " " + gem.Name;
            return new Item
            {
                Name = tierName,
                ZhName = (string.IsNullOrWhiteSpace(tier.Zh) ? "" : tier.Zh) + gem.Zh,
                ShortId = gem.Id,
                Kind = ItemKind.Misc,
                GemId = gem.Id,
                GemTier = tier.Id,
                Depth = 1,
                Source = "drop",
                BasesStored = true,
                EffectsRolled = true
            };
        }

        public static int EnchantSlots(Item item)
        {
            var grade = item == null ? null : EffectCatalog.Quality.Find(item.QualityId);
            if (grade != null)
            {
                return Math.Max(0, grade.EnchantSlots);
            }

            return Math.Max(0, EffectCatalog.Enchantments.MaxEnchantments);
        }

        public static int GearHpBonus(Item? armor)
        {
            if (armor == null || armor.Sockets == null)
            {
                return 0;
            }

            var hp = 0;
            foreach (var socket in armor.Sockets)
            {
                string gemId;
                string tierId;
                if (!SplitSocket(socket, out gemId, out tierId))
                {
                    continue;
                }

                var gem = EffectCatalog.Gems.FindGem(gemId);
                var tier = EffectCatalog.Gems.FindTier(tierId);
                if (gem != null)
                {
                    hp += Scale(gem.ArmorHp, tier);
                }
            }

            return UpgradeCatalog.ClampStat(hp);
        }

        public static bool SplitSocket(string? socket, out string gemId, out string tierId)
        {
            gemId = "";
            tierId = "normal";
            if (string.IsNullOrWhiteSpace(socket))
            {
                return false;
            }

            var parts = socket.Split(':');
            if (parts.Length == 1)
            {
                gemId = parts[0];
                return true;
            }

            tierId = parts[0];
            gemId = parts[1];
            return gemId.Length > 0;
        }

        public static void ApplyCreatureStats(MonsterSpawn spawn)
        {
            if (spawn == null || spawn.Modifiers == null)
            {
                return;
            }

            double hp = 1, atk = 1, def = 1;
            foreach (var applied in spawn.Modifiers)
            {
                var defn = EffectCatalog.Modifiers.Find(applied.Id);
                if (defn == null)
                {
                    continue;
                }

                hp *= SafeMul(defn.HpMul);
                atk *= SafeMul(defn.AtkMul);
                def *= SafeMul(defn.DefMul);
            }

            spawn.MaxHp = Math.Max(1, (int)Math.Round(spawn.MaxHp * hp));
            spawn.Hp = spawn.MaxHp;
            spawn.Atk = Math.Max(1, (int)Math.Round(spawn.Atk * atk));
            spawn.Def = Math.Max(0, (int)Math.Round(spawn.Def * def));
        }

        public static void ApplyItemEffects(Item item)
        {
            RecomputeItem(item);
        }

        private static void ApplyModifierStats(Item item)
        {
            if (item.Modifiers == null)
            {
                return;
            }

            foreach (var applied in item.Modifiers)
            {
                var defn = EffectCatalog.Modifiers.Find(applied.Id);
                if (defn == null)
                {
                    continue;
                }

                item.AtkBonus += defn.ItemAtkDelta;
                item.DefBonus += defn.ItemDefDelta;
                if (defn.ItemHealMul > 0 && Math.Abs(defn.ItemHealMul - 1) > 0.001)
                {
                    item.HealAmount = Math.Max(1, (int)Math.Round(item.HealAmount * defn.ItemHealMul));
                }

                item.ValueMul *= SafeMul(defn.ValueMul);
                item.DurabilityMul *= SafeMul(defn.DurabilityMul);
            }
        }

        private static void ApplyQualityStats(Item item)
        {
            var grade = EffectCatalog.Quality.Find(item.QualityId);
            if (grade == null)
            {
                return;
            }

            if (item.Kind == ItemKind.Weapon)
            {
                item.AtkBonus += grade.StatBonus;
            }
            else if (item.Kind == ItemKind.Armor)
            {
                item.DefBonus += grade.StatBonus;
            }
        }

        private static void ApplyEnchantmentStats(Item item)
        {
            if (item.Enchantments == null)
            {
                return;
            }

            foreach (var applied in item.Enchantments)
            {
                var defn = EffectCatalog.Enchantments.FindEnchantment(applied.Id);
                if (defn == null)
                {
                    continue;
                }

                var power = Math.Max(1, applied.Power);
                item.AtkBonus += defn.AtkBonus * power;
                item.DefBonus += defn.DefBonus * power;
            }
        }

        private static void ApplyGemStats(Item item)
        {
            if (item.Sockets == null)
            {
                return;
            }

            foreach (var socket in item.Sockets)
            {
                string gemId;
                string tierId;
                if (!SplitSocket(socket, out gemId, out tierId))
                {
                    continue;
                }

                var gem = EffectCatalog.Gems.FindGem(gemId);
                var tier = EffectCatalog.Gems.FindTier(tierId);
                if (gem == null)
                {
                    continue;
                }

                if (item.Kind == ItemKind.Weapon)
                {
                    item.AtkBonus += Scale(gem.WeaponAtk, tier);
                }
                else if (item.Kind == ItemKind.Armor)
                {
                    item.DefBonus += Scale(gem.ArmorDef, tier);
                }
            }
        }

        private static void ApplyUpgradeStats(Item item)
        {
            var level = UpgradeCatalog.ClampLevel(item.UpgradeLevel);
            item.UpgradeLevel = level;
            if (level <= 0)
            {
                return;
            }

            var rules = EffectCatalog.Upgrades;
            if (item.Kind == ItemKind.Weapon)
            {
                item.AtkBonus = UpgradeCatalog.ClampStat((long)item.AtkBonus + (long)level * Math.Max(0, rules.WeaponAtkPerLevel));
            }
            else if (item.Kind == ItemKind.Armor)
            {
                item.DefBonus = UpgradeCatalog.ClampStat((long)item.DefBonus + (long)level * Math.Max(0, rules.ArmorDefPerLevel));
            }
        }

        public static int EffectiveAtk(BattleUnit unit, Character? character)
        {
            var atk = unit.Atk;
            if (character != null && character.Weapon != null)
            {
                atk = character.BaseAtk + AffinityCatalogLive.Current.EffectiveAtk(character, character.Weapon);
            }

            atk += EnchantAtk(unit);
            return Math.Max(1, (int)Math.Round(atk * StatusMul(unit, true)));
        }

        public static int EffectiveDef(BattleUnit unit, Character? character)
        {
            var def = unit.Def;
            if (character != null)
            {
                def = character.BaseDef + AffinityCatalogLive.Current.EffectiveDef(character, character.Armor);
            }

            def += EnchantDef(unit);
            return Math.Max(0, (int)Math.Round(def * StatusMul(unit, false)));
        }

        public static int AttackIntervalMs(BattleUnit unit, int baseMs)
        {
            var spd = StatusSpd(unit);
            var ms = (int)Math.Round(baseMs / Math.Max(0.4, spd));
            return ms < 200 ? 200 : ms;
        }

        public static string ApplyOnHit(BattleUnit attacker, BattleUnit defender, Character? attackerCharacter, ref int damage)
        {
            var extra = new StringBuilder();
            var enchants = attacker.Enchantments ?? new List<AppliedEnchantment>();
            if (attackerCharacter != null && attackerCharacter.Weapon != null && attackerCharacter.Weapon.Enchantments != null)
            {
                enchants = attackerCharacter.Weapon.Enchantments;
            }

            ApplySocketHits(attacker, defender, extra);

            var spellMul = 1.0;
            if (attackerCharacter != null && attackerCharacter.Weapon != null)
            {
                spellMul = AffinityCatalogLive.Current.Resolve(attackerCharacter, attackerCharacter.Weapon).SpellMul;
            }

            foreach (var applied in enchants)
            {
                var defn = EffectCatalog.Enchantments.FindEnchantment(applied.Id);
                if (defn == null)
                {
                    continue;
                }

                var power = Math.Max(1, applied.Power);
                if (defn.FireDamage > 0)
                {
                    var fire = Math.Max(0, (int)Math.Round(defn.FireDamage * power * spellMul));
                    defender.Hp = Math.Max(0, defender.Hp - fire);
                    extra.Append(" Fire ").Append(fire).Append('.');
                }

                if (defn.HolyVsUndead > 0 && IsUndead(defender))
                {
                    var holy = Math.Max(0, (int)Math.Round(defn.HolyVsUndead * power * spellMul));
                    defender.Hp = Math.Max(0, defender.Hp - holy);
                    extra.Append(" Holy ").Append(holy).Append('.');
                }

                if (defn.FrostSlowMs > 0)
                {
                    defender.NextAttackMs += (int)Math.Round(defn.FrostSlowMs * power * spellMul);
                }

                if (defn.Lifesteal > 0)
                {
                    var heal = Math.Max(1, (int)Math.Round(damage * defn.Lifesteal * power * spellMul));
                    attacker.Hp = Math.Min(attacker.MaxHp, attacker.Hp + heal);
                }
            }

            var holyLight = FindStatus(attacker, "holy-light");
            if (holyLight != null && IsUndead(defender))
            {
                var defn = EffectCatalog.Enchantments.FindStatus("holy-light");
                var holy = defn != null ? Math.Max(1, defn.HolyVsUndead) : 2;
                defender.Hp = Math.Max(0, defender.Hp - holy);
                extra.Append(" Holy Light ").Append(holy).Append('.');
            }

            return extra.ToString();
        }

        public static void ApplyStatus(List<ActiveStatus> list, string statusId, long now)
        {
            var defn = EffectCatalog.Enchantments.FindStatus(statusId);
            if (defn == null || list == null)
            {
                return;
            }

            ActiveStatus? existing = null;
            for (var i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i].Id, statusId, StringComparison.OrdinalIgnoreCase))
                {
                    existing = list[i];
                    break;
                }
            }

            var expires = defn.DurationMs > 0 ? now + defn.DurationMs : 0;
            if (existing == null)
            {
                list.Add(new ActiveStatus { Id = defn.Id, Stacks = 1, ExpiresAtMs = expires });
                return;
            }

            var stacking = (defn.Stacking ?? "refresh").ToLowerInvariant();
            if (stacking == "ignore")
            {
                return;
            }

            if (stacking == "stack")
            {
                existing.Stacks = Math.Min(Math.Max(1, defn.MaxStacks), existing.Stacks + 1);
            }

            existing.ExpiresAtMs = expires;
        }

        public static void TickStatuses(List<ActiveStatus>? list, long now, ref int hp, int maxHp)
        {
            if (list == null)
            {
                return;
            }

            for (var i = list.Count - 1; i >= 0; i--)
            {
                var status = list[i];
                var defn = EffectCatalog.Enchantments.FindStatus(status.Id);
                if (defn != null && defn.RegenPerTick > 0 && hp > 0)
                {
                    hp = Math.Min(maxHp, hp + defn.RegenPerTick * Math.Max(1, status.Stacks));
                }

                if (status.ExpiresAtMs > 0 && now >= status.ExpiresAtMs)
                {
                    list.RemoveAt(i);
                }
            }
        }

        public static bool IsLocked(Chest chest)
        {
            return HasModifier(chest.Modifiers, "locked") && !chest.Unlocked;
        }

        public static ModifierDef? Trap(Chest chest)
        {
            if (chest.Modifiers == null)
            {
                return null;
            }

            foreach (var applied in chest.Modifiers)
            {
                var defn = EffectCatalog.Modifiers.Find(applied.Id);
                if (defn != null && defn.TrapDamage > 0)
                {
                    return defn;
                }
            }

            return null;
        }

        public static string UnlockItem(Chest chest)
        {
            if (chest.Modifiers == null)
            {
                return "iron-key";
            }

            foreach (var applied in chest.Modifiers)
            {
                var defn = EffectCatalog.Modifiers.Find(applied.Id);
                if (defn != null && defn.Locked)
                {
                    return string.IsNullOrWhiteSpace(defn.UnlockItem) ? "iron-key" : defn.UnlockItem;
                }
            }

            return "iron-key";
        }

        public static double ChestGoldMul(Chest chest)
        {
            var mul = 1.0;
            if (chest.Modifiers == null)
            {
                return mul;
            }

            foreach (var applied in chest.Modifiers)
            {
                var defn = EffectCatalog.Modifiers.Find(applied.Id);
                if (defn != null)
                {
                    mul *= SafeMul(defn.GoldMul);
                }
            }

            return mul;
        }

        public static bool HasModifier(List<AppliedModifier>? list, string id)
        {
            if (list == null)
            {
                return false;
            }

            for (var i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i].Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        public static void RevealHidden(List<AppliedModifier>? list)
        {
            if (list == null)
            {
                return;
            }

            for (var i = 0; i < list.Count; i++)
            {
                list[i].Revealed = true;
            }
        }

        private static List<AppliedModifier> RollModifiers(Random rng, string kind, int max, double noneChance)
        {
            var rolled = new List<AppliedModifier>();
            if (max <= 0 || rng.NextDouble() < noneChance)
            {
                return rolled;
            }

            var count = 1 + rng.Next(max);
            var usedGroups = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var usedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var n = 0; n < count; n++)
            {
                var pick = PickModifier(rng, kind, usedGroups, usedIds);
                if (pick == null)
                {
                    break;
                }

                rolled.Add(new AppliedModifier { Id = pick.Id, Revealed = !pick.Hidden });
                usedIds.Add(pick.Id);
                if (!string.IsNullOrWhiteSpace(pick.Group))
                {
                    usedGroups.Add(pick.Group);
                }
            }

            return rolled;
        }

        private static ModifierDef? PickModifier(Random rng, string kind, HashSet<string> usedGroups, HashSet<string> usedIds)
        {
            var pool = new List<ModifierDef>();
            var total = 0;
            var catalog = EffectCatalog.Modifiers.Modifiers;
            for (var i = 0; i < catalog.Count; i++)
            {
                var mod = catalog[i];
                if (!mod.AppliesTo(kind) || mod.Weight <= 0 || usedIds.Contains(mod.Id))
                {
                    continue;
                }

                var excluded = EffectCatalog.Modifiers.ExcludedAtSpawn;
                if (excluded != null && excluded.Exists(x => string.Equals(x, mod.Id, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(mod.Group) && usedGroups.Contains(mod.Group))
                {
                    continue;
                }

                pool.Add(mod);
                total += mod.Weight;
            }

            if (pool.Count == 0 || total <= 0)
            {
                return null;
            }

            var roll = rng.Next(total);
            for (var i = 0; i < pool.Count; i++)
            {
                roll -= pool[i].Weight;
                if (roll < 0)
                {
                    return pool[i];
                }
            }

            return pool[pool.Count - 1];
        }

        private static bool CanRoll(Item item)
        {
            if (!string.IsNullOrWhiteSpace(item.ScrollKind) || !string.IsNullOrWhiteSpace(item.GemId))
            {
                return false;
            }

            if (string.Equals(item.ShortId, "iron-key", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return item.Kind == ItemKind.Weapon || item.Kind == ItemKind.Armor || item.Kind == ItemKind.Potion || item.Kind == ItemKind.Misc;
        }

        public static string RollQuality(Random rng, bool allowNone)
        {
            var catalog = EffectCatalog.Quality;
            if (catalog.Grades == null || catalog.Grades.Count == 0 || (allowNone && rng.NextDouble() < catalog.NoneChance))
            {
                return "";
            }

            var total = 0;
            for (var i = 0; i < catalog.Grades.Count; i++)
            {
                total += Math.Max(0, catalog.Grades[i].Weight);
            }

            if (total <= 0)
            {
                return "";
            }

            var roll = rng.Next(total);
            for (var i = 0; i < catalog.Grades.Count; i++)
            {
                roll -= Math.Max(0, catalog.Grades[i].Weight);
                if (roll < 0)
                {
                    return catalog.Grades[i].Id;
                }
            }

            return catalog.Grades[catalog.Grades.Count - 1].Id;
        }

        private static void RollSockets(Random rng, Item item)
        {
            var gems = EffectCatalog.Gems;
            if (gems.SocketChance <= 0 || (gems.SocketChance < 1 && rng.NextDouble() >= gems.SocketChance))
            {
                item.SocketCount = 0;
                return;
            }
            var min = item.Kind == ItemKind.Weapon ? gems.WeaponSocketMin : gems.ArmorSocketMin;
            var max = item.Kind == ItemKind.Weapon ? gems.WeaponSocketMax : gems.ArmorSocketMax;
            if (max < min)
            {
                max = min;
            }

            var count = min + (max > min ? rng.Next(max - min + 1) : 0);
            var grade = EffectCatalog.Quality.Find(item.QualityId);
            if (grade != null)
            {
                count += Math.Max(0, grade.SocketBonus);
            }

            if (count > 12)
            {
                count = 12;
            }

            item.SocketCount = Math.Max(0, count);
            item.Sockets = new List<string>();
            for (var i = 0; i < item.SocketCount; i++)
            {
                item.Sockets.Add("");
            }
        }

        private static GemTierDef PickTier(Random rng)
        {
            var tiers = EffectCatalog.Gems.Tiers;
            if (tiers == null || tiers.Count == 0)
            {
                return new GemTierDef { Id = "normal", Mul = 1 };
            }

            var total = 0;
            for (var i = 0; i < tiers.Count; i++)
            {
                total += Math.Max(0, tiers[i].Weight);
            }

            if (rng == null || total <= 0)
            {
                return tiers[0];
            }

            var roll = rng.Next(total);
            for (var i = 0; i < tiers.Count; i++)
            {
                roll -= Math.Max(0, tiers[i].Weight);
                if (roll < 0)
                {
                    return tiers[i];
                }
            }

            return tiers[tiers.Count - 1];
        }

        private static void ApplySocketHits(BattleUnit attacker, BattleUnit defender, StringBuilder extra)
        {
            if (attacker.WeaponSockets == null)
            {
                return;
            }

            foreach (var socket in attacker.WeaponSockets)
            {
                string gemId;
                string tierId;
                if (!SplitSocket(socket, out gemId, out tierId))
                {
                    continue;
                }

                var gem = EffectCatalog.Gems.FindGem(gemId);
                var tier = EffectCatalog.Gems.FindTier(tierId);
                if (gem == null)
                {
                    continue;
                }

                var fire = Scale(gem.WeaponFire, tier);
                if (fire > 0)
                {
                    defender.Hp = Math.Max(0, defender.Hp - fire);
                    extra.Append(" Fire ").Append(fire).Append('.');
                }

                var frost = Scale(gem.WeaponFrostMs, tier);
                if (frost > 0)
                {
                    defender.NextAttackMs += frost;
                }
            }
        }

        private static int Scale(int value, GemTierDef? tier)
        {
            var mul = tier == null || tier.Mul <= 0 ? 1 : tier.Mul;
            return UpgradeCatalog.ClampStat((long)Math.Round(value * mul));
        }

        private static List<AppliedEnchantment> RollEnchantments(Random rng, Item item)
        {
            var rolled = new List<AppliedEnchantment>();
            var catalog = EffectCatalog.Enchantments;
            var slots = EnchantSlots(item);
            if (slots <= 0 || rng.NextDouble() < catalog.NoneChance)
            {
                return rolled;
            }

            var kind = KindName(item);
            var count = 1;
            if (slots > 1 && rng.NextDouble() < 0.25)
            {
                count = Math.Min(2, slots);
            }

            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var n = 0; n < count; n++)
            {
                var pick = PickEnchantment(rng, kind, used);
                if (pick == null)
                {
                    break;
                }

                var min = Math.Max(1, pick.MinPower);
                var max = Math.Max(min, pick.MaxPower);
                var power = min + (max > min ? rng.Next(max - min + 1) : 0);
                if (string.Equals(pick.Rarity, "rare", StringComparison.OrdinalIgnoreCase) && rng.NextDouble() < 0.5)
                {
                    power = max;
                }

                rolled.Add(new AppliedEnchantment { Id = pick.Id, Power = power });
                used.Add(pick.Id);
            }

            return rolled;
        }

        private static EnchantmentDef? PickEnchantment(Random rng, string kind, HashSet<string> used)
        {
            var pool = new List<EnchantmentDef>();
            var total = 0;
            foreach (var ench in EffectCatalog.Enchantments.Enchantments)
            {
                if (!ench.AppliesTo(kind) || ench.Weight <= 0 || used.Contains(ench.Id))
                {
                    continue;
                }

                pool.Add(ench);
                total += ench.Weight;
            }

            if (pool.Count == 0 || total <= 0)
            {
                return null;
            }

            var roll = rng.Next(total);
            foreach (var ench in pool)
            {
                roll -= ench.Weight;
                if (roll < 0)
                {
                    return ench;
                }
            }

            return pool[pool.Count - 1];
        }

        
        private static List<ActiveStatus> RollInnateStatuses(Random rng, MonsterSpawn spawn)
        {
            var list = new List<ActiveStatus>();
            var rules = EffectCatalog.Modifiers.InnateRules;
            if (rules == null || EffectCatalog.Enchantments.Statuses == null)
            {
                return list;
            }

            bool Contains(List<string>? values, string value) =>
                values != null && values.Exists(x => string.Equals(x, value, StringComparison.OrdinalIgnoreCase));

            foreach (var rule in rules)
            {
                if (rule == null || Contains(rule.ExcludedTemplates, spawn.TemplateId)) continue;
                var status = EffectCatalog.Enchantments.FindStatus(rule.StatusId);
                if (status == null || !status.Innate || status.Weight <= 0) continue;
                if (status.Id.StartsWith("food:", StringComparison.OrdinalIgnoreCase)) continue;

                var specific = Contains(rule.Templates, spawn.TemplateId);
                double chance;
                if (spawn.Elite && (rule.Elites || specific)) chance = rule.EliteChance;
                else if (specific) chance = rule.Chance;
                else continue;

                if (chance > 0 && rng.NextDouble() < chance &&
                    !list.Exists(x => string.Equals(x.Id, status.Id, StringComparison.OrdinalIgnoreCase)))
                {
                    list.Add(new ActiveStatus { Id = status.Id, Stacks = 1, ExpiresAtMs = 0 });
                    // At most one innate status per creature.
                    break;
                }
            }

            return list;
        }

        private static double StatusMul(BattleUnit unit, bool attack)
        {
            var mul = 1.0;
            if (unit.Statuses == null)
            {
                return mul;
            }

            foreach (var status in unit.Statuses)
            {
                if (status != null && status.EarnedFromFeeding)
                {
                    if (unit.IsMonster && status.FeedingBuff != null)
                        mul *= SafeMul(attack ? status.FeedingBuff.AtkMul : status.FeedingBuff.DefMul);
                    continue;
                }

                var defn = EffectCatalog.Enchantments.FindStatus(status!.Id);
                if (defn == null)
                {
                    continue;
                }

                var factor = attack ? SafeMul(defn.AtkMul) : SafeMul(defn.DefMul);
                for (var i = 0; i < Math.Max(1, status.Stacks); i++)
                {
                    mul *= factor;
                }
            }

            return mul;
        }

        private static double StatusSpd(BattleUnit unit)
        {
            var mul = 1.0;
            if (unit.Statuses == null)
            {
                return mul;
            }

            foreach (var status in unit.Statuses)
            {
                if (status != null && IsEarnedNpcFood(status))
                {
                    if (unit.IsMonster && status.FeedingBuff != null)
                        mul *= SafeMul(status.FeedingBuff.SpdMul);
                    continue;
                }
                var defn = EffectCatalog.Enchantments.FindStatus(status!.Id);
                if (defn != null)
                {
                    mul *= SafeMul(defn.SpdMul);
                }
            }

            return mul;
        }

        private static int EnchantAtk(BattleUnit unit)
        {
            var bonus = 0;
            if (unit.Enchantments == null)
            {
                return 0;
            }

            foreach (var applied in unit.Enchantments)
            {
                var defn = EffectCatalog.Enchantments.FindEnchantment(applied.Id);
                if (defn != null)
                {
                    bonus += defn.AtkBonus * Math.Max(1, applied.Power);
                }
            }

            return bonus;
        }

        private static int EnchantDef(BattleUnit unit)
        {
            var bonus = 0;
            if (unit.ArmorEnchantments == null)
            {
                return 0;
            }

            foreach (var applied in unit.ArmorEnchantments)
            {
                var defn = EffectCatalog.Enchantments.FindEnchantment(applied.Id);
                if (defn != null)
                {
                    bonus += defn.DefBonus * Math.Max(1, applied.Power);
                }
            }

            return bonus;
        }

        private static ActiveStatus? FindStatus(BattleUnit unit, string id)
        {
            if (unit.Statuses == null)
            {
                return null;
            }

            foreach (var status in unit.Statuses)
            {
                if (string.Equals(status.Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    return status;
                }
            }

            return null;
        }

        private static bool IsUndead(BattleUnit unit)
        {
            return string.Equals(unit.TemplateId, "skeleton", StringComparison.OrdinalIgnoreCase);
        }

        private static string KindName(Item item)
        {
            switch (item.Kind)
            {
                case ItemKind.Weapon: return "weapon";
                case ItemKind.Armor: return "armor";
                case ItemKind.Potion: return "potion";
                default: return "misc";
            }
        }

        private static double SafeMul(double value)
        {
            return value <= 0 ? 1 : value;
        }
    }
}
