using System;
using System.Collections.Generic;

namespace Game.Core
{
    public sealed class AppliedEnchantment
    {
        public string Id { get; set; } = "";
        public int Power { get; set; } = 1;
    }

    public sealed class ActiveStatus
    {
        public string Id { get; set; } = "";
        public int Stacks { get; set; } = 1;
        public long ExpiresAtMs { get; set; }
        /// <summary>True only when an NPC accepted and ate food offered by a player.</summary>
        public bool EarnedFromFeeding { get; set; }
        public NpcFoodBuff? FeedingBuff { get; set; }
    }

    public sealed class EnchantmentDef
    {
        public string Id { get; set; } = "";
        public string En { get; set; } = "";
        public string Zh { get; set; } = "";
        public string DescriptionEn { get; set; } = "";
        public string DescriptionZh { get; set; } = "";
        public List<string> Kinds { get; set; } = new List<string>();
        public int Weight { get; set; } = 10;
        public string Rarity { get; set; } = "common";
        public bool Negative { get; set; }
        public int MinPower { get; set; } = 1;
        public int MaxPower { get; set; } = 1;
        public int AtkBonus { get; set; }
        public int DefBonus { get; set; }
        public int FireDamage { get; set; }
        public int FrostSlowMs { get; set; }
        public double Lifesteal { get; set; }
        public int HolyVsUndead { get; set; }
        public string Todo { get; set; } = "";

        public bool AppliesTo(string kind)
        {
            if (Kinds == null || Kinds.Count == 0)
            {
                return true;
            }

            for (var i = 0; i < Kinds.Count; i++)
            {
                if (string.Equals(Kinds[i], kind, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(Kinds[i], "item", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }
    }

    public sealed class StatusDef
    {
        public string Id { get; set; } = "";
        public string En { get; set; } = "";
        public string Zh { get; set; } = "";
        public string DescriptionEn { get; set; } = "";
        public string DescriptionZh { get; set; } = "";
        public bool Negative { get; set; }
        public bool Innate { get; set; }
        public int Weight { get; set; } = 10;
        public int DurationMs { get; set; }
        public string Stacking { get; set; } = "refresh";
        public int MaxStacks { get; set; } = 1;
        public double AtkMul { get; set; } = 1;
        public double DefMul { get; set; } = 1;
        public double SpdMul { get; set; } = 1;
        public int RegenPerTick { get; set; }
        public int HolyVsUndead { get; set; }
        public string Todo { get; set; } = "";
    }

    public sealed class SpellDef
    {
        public string Id { get; set; } = "";
        public string En { get; set; } = "";
        public string Zh { get; set; } = "";
        public string StatusId { get; set; } = "";
        public int ManaCost { get; set; } = 4;
        public bool TargetSelf { get; set; }
    }

    public sealed class EnchantmentCatalog
    {
        public int MaxEnchantments { get; set; } = 2;
        public double NoneChance { get; set; } = 0.96;
        public int StartingMana { get; set; } = 20;
        public List<EnchantmentDef> Enchantments { get; set; } = new List<EnchantmentDef>();
        public List<StatusDef> Statuses { get; set; } = new List<StatusDef>();
        public List<SpellDef> Spells { get; set; } = new List<SpellDef>();

        public EnchantmentDef? FindEnchantment(string id)
        {
            return Find(Enchantments, id, e => e.Id);
        }

        public StatusDef? FindStatus(string id)
        {
            return Find(Statuses, id, s => s.Id);
        }

        public SpellDef? FindSpell(string id)
        {
            if (Spells == null || string.IsNullOrWhiteSpace(id))
            {
                return null;
            }

            for (var i = 0; i < Spells.Count; i++)
            {
                var spell = Spells[i];
                if (string.Equals(spell.Id, id, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(spell.En, id, StringComparison.OrdinalIgnoreCase))
                {
                    return spell;
                }
            }

            return null;
        }

        public string? Validate()
        {
            if (MaxEnchantments < 0)
            {
                return "maxEnchantments cannot be negative.";
            }

            if (NoneChance < 0 || NoneChance > 1)
            {
                return "enchantment noneChance must be between 0 and 1.";
            }

            if (Enchantments == null) Enchantments = new List<EnchantmentDef>();
            if (Statuses == null) Statuses = new List<StatusDef>();
            if (Spells == null) Spells = new List<SpellDef>();

            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < Enchantments.Count; i++)
            {
                if (string.IsNullOrWhiteSpace(Enchantments[i].Id) || string.IsNullOrWhiteSpace(Enchantments[i].En) ||
                    string.IsNullOrWhiteSpace(Enchantments[i].Zh) || string.IsNullOrWhiteSpace(Enchantments[i].DescriptionEn) ||
                    string.IsNullOrWhiteSpace(Enchantments[i].DescriptionZh))
                {
                    return "Each enchantment needs English and zh-TW names and descriptions.";
                }

                if (!ids.Add(Enchantments[i].Id))
                {
                    return "Duplicate enchantment id: " + Enchantments[i].Id;
                }
            }

            ids.Clear();
            for (var i = 0; i < Statuses.Count; i++)
            {
                if (string.IsNullOrWhiteSpace(Statuses[i].Id) || string.IsNullOrWhiteSpace(Statuses[i].En) ||
                    string.IsNullOrWhiteSpace(Statuses[i].Zh) || string.IsNullOrWhiteSpace(Statuses[i].DescriptionEn) ||
                    string.IsNullOrWhiteSpace(Statuses[i].DescriptionZh))
                {
                    return "Each status needs English and zh-TW names and descriptions.";
                }

                if (!ids.Add(Statuses[i].Id))
                {
                    return "Duplicate status id: " + Statuses[i].Id;
                }
            }

            for (var i = 0; i < Spells.Count; i++)
            {
                if (FindStatus(Spells[i].StatusId) == null)
                {
                    return "Spell " + Spells[i].Id + " uses unknown status " + Spells[i].StatusId + ".";
                }
            }

            return null;
        }

        public static EnchantmentCatalog CreateDefault()
        {
            var catalog = new EnchantmentCatalog();
            catalog.Enchantments.Add(Ench("flaming", "Flaming", "火焰", "Adds fire damage.", "附加火焰傷害。", "weapon", 8, "uncommon", false, 1, 2, 0, 0, 2, 0, 0, 0));
            catalog.Enchantments.Add(Ench("frost", "Frost", "冰霜", "Slows the target's next attack.", "延遲目標的下次攻擊。", "weapon", 7, "uncommon", false, 1, 2, 0, 0, 0, 400, 0, 0));
            catalog.Enchantments.Add(Ench("lifesteal", "Lifesteal", "吸血", "Returns a little health on hit.", "命中時回復少量生命。", "weapon", 5, "rare", false, 1, 2, 0, 0, 0, 0, 0.25, 0));
            catalog.Enchantments.Add(Ench("holy", "Holy", "神聖", "Extra damage against undead.", "對不死生物造成額外傷害。", "weapon", 5, "rare", false, 1, 2, 0, 0, 0, 0, 0, 3));
            catalog.Enchantments.Add(Ench("sharpness", "Sharpness", "鋒銳", "Raises attack.", "提高攻擊。", "weapon", 10, "common", false, 1, 2, 1, 0, 0, 0, 0, 0));
            catalog.Enchantments.Add(Ench("protection", "Protection", "防護", "Raises defense.", "提高防禦。", "armor", 10, "common", false, 1, 2, 0, 1, 0, 0, 0, 0));
            catalog.Enchantments.Add(Ench("cursed", "Curse", "詛咒", "A negative enchantment that weakens the item.", "負向附魔，削弱這件物品。", "item", 4, "rare", true, 1, 1, -1, -1, 0, 0, 0, 0));

            catalog.Statuses.Add(Stat("berserk", "Berserk", "狂暴", "Attack rises and defense falls.", "攻擊提高，防禦下降。", false, true, 8, 0, "refresh", 1, 1.25, 0.8, 1, 0, 0));
            catalog.Statuses.Add(Stat("holy-light", "Holy Light", "聖光", "Regenerates and hits undead harder.", "持續回復，並對不死生物造成額外傷害。", false, true, 6, 0, "refresh", 1, 1, 1.1, 1, 1, 2));
            catalog.Statuses.Add(Stat("bless", "Bless", "祝福", "Defense is raised for a short time.", "短時間內提高防禦。", false, false, 0, 20000, "refresh", 1, 1, 1.25, 1, 0, 0));
            catalog.Statuses.Add(Stat("weaken", "Weaken", "虛弱", "Attack is lowered for a short time.", "短時間內降低攻擊。", true, false, 0, 20000, "refresh", 1, 0.75, 1, 1, 0, 0));
            catalog.Statuses.Add(Stat("haste", "Haste", "加速", "Attacks come sooner for a short time.", "短時間內攻擊更快。", false, false, 0, 15000, "refresh", 1, 1, 1, 1.35, 0, 0));

            catalog.Spells.Add(new SpellDef { Id = "bless", En = "Bless", Zh = "祝福", StatusId = "bless", ManaCost = 4, TargetSelf = true });
            catalog.Spells.Add(new SpellDef { Id = "weaken", En = "Weaken", Zh = "虛弱", StatusId = "weaken", ManaCost = 4, TargetSelf = false });
            catalog.Spells.Add(new SpellDef { Id = "haste", En = "Haste", Zh = "加速", StatusId = "haste", ManaCost = 5, TargetSelf = true });
            return catalog;
        }

        private static T? Find<T>(List<T> list, string id, Func<T, string> idOf) where T : class
        {
            if (list == null || string.IsNullOrWhiteSpace(id))
            {
                return null;
            }

            for (var i = 0; i < list.Count; i++)
            {
                if (string.Equals(idOf(list[i]), id, StringComparison.OrdinalIgnoreCase))
                {
                    return list[i];
                }
            }

            return null;
        }

        private static EnchantmentDef Ench(string id, string en, string zh, string den, string dzh, string kind, int weight, string rarity, bool negative, int min, int max, int atk, int def, int fire, int frost, double steal, int holy)
        {
            return new EnchantmentDef
            {
                Id = id, En = en, Zh = zh, DescriptionEn = den, DescriptionZh = dzh,
                Kinds = new List<string> { kind }, Weight = weight, Rarity = rarity, Negative = negative,
                MinPower = min, MaxPower = max, AtkBonus = atk, DefBonus = def, FireDamage = fire,
                FrostSlowMs = frost, Lifesteal = steal, HolyVsUndead = holy
            };
        }

        private static StatusDef Stat(string id, string en, string zh, string den, string dzh, bool negative, bool innate, int weight, int duration, string stacking, int maxStacks, double atk, double def, double spd, int regen, int holy)
        {
            return new StatusDef
            {
                Id = id, En = en, Zh = zh, DescriptionEn = den, DescriptionZh = dzh,
                Negative = negative, Innate = innate, Weight = weight, DurationMs = duration,
                Stacking = stacking, MaxStacks = maxStacks, AtkMul = atk, DefMul = def, SpdMul = spd,
                RegenPerTick = regen, HolyVsUndead = holy
            };
        }
    }

    /// <summary>Live catalogs used by labels and combat. The host content pack replaces them on reload.</summary>
    public static class EffectCatalog
    {
        public static QuirkyStatusCatalog QuirkyStatuses { get; set; } = QuirkyStatusCatalog.CreateDefault();
        public static ModifierCatalog Modifiers { get; private set; } = ModifierCatalog.CreateDefault();
        public static EnchantmentCatalog Enchantments { get; private set; } = EnchantmentCatalog.CreateDefault();

        public static List<ItemTemplate> Items { get; private set; } = new List<ItemTemplate>();

        public static void Set(ContentPack? pack)
        {
            Items = pack != null && pack.Items != null ? pack.Items : new List<ItemTemplate>();
            Modifiers = pack != null && pack.Modifiers != null ? pack.Modifiers : ModifierCatalog.CreateDefault();
            Enchantments = pack != null && pack.Enchantments != null ? pack.Enchantments : EnchantmentCatalog.CreateDefault();
            Gems = pack != null && pack.Gems != null ? pack.Gems : GemCatalog.CreateDefault();
            Quality = pack != null && pack.Quality != null ? pack.Quality : QualityCatalog.CreateDefault();
            Upgrades = pack != null && pack.Upgrades != null ? pack.Upgrades : UpgradeCatalog.CreateDefault();
            Skills = pack != null && pack.Skills != null ? pack.Skills : SkillCatalog.CreateDefault();
            ClassCatalogLive.Set(pack != null ? pack.Classes : null);
            AffinityCatalogLive.Set(pack != null ? pack.Affinities : null);
        }

        public static GemCatalog Gems { get; private set; } = GemCatalog.CreateDefault();
        public static QualityCatalog Quality { get; private set; } = QualityCatalog.CreateDefault();
        public static UpgradeCatalog Upgrades { get; private set; } = UpgradeCatalog.CreateDefault();
        public static FoodCatalog Foods { get; private set; } = FoodCatalog.CreateDefault();
        public static SpatialSkillCatalog SpatialSkills { get; private set; } = SpatialSkillCatalog.CreateDefault();
        public static SkillCatalog Skills { get; private set; } = SkillCatalog.CreateDefault();
    }
}
