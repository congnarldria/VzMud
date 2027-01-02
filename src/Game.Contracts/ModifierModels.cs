using System;
using System.Collections.Generic;

namespace Game.Core
{
    /// <summary>One rolled modifier kept on a creature, item, chest, or corpse.</summary>
    public sealed class AppliedModifier
    {
        public string Id { get; set; } = "";
        public bool Revealed { get; set; } = true;
    }

    /// <summary>Data-driven adjective or affix. Empty numeric fields mean no change.</summary>
    public sealed class ModifierDef
    {
        public string Id { get; set; } = "";
        public string En { get; set; } = "";
        public string Zh { get; set; } = "";
        public List<string> Kinds { get; set; } = new List<string>();
        public string Group { get; set; } = "";
        public int Weight { get; set; } = 10;
        public string Rarity { get; set; } = "common";
        public bool Negative { get; set; }
        public bool Hidden { get; set; }
        public double HpMul { get; set; } = 1;
        public double AtkMul { get; set; } = 1;
        public double DefMul { get; set; } = 1;
        public int ItemAtkDelta { get; set; }
        public int ItemDefDelta { get; set; }
        public double ItemHealMul { get; set; } = 1;
        public double ValueMul { get; set; } = 1;
        public double DurabilityMul { get; set; } = 1;
        public int LootQuality { get; set; }
        public double GoldMul { get; set; } = 1;
        public int TrapDamage { get; set; }
        public bool Locked { get; set; }
        public string UnlockItem { get; set; } = "";
        public string Todo { get; set; } = "";

        public bool AppliesTo(string kind)
        {
            if (Kinds == null || Kinds.Count == 0)
            {
                return true;
            }

            for (var i = 0; i < Kinds.Count; i++)
            {
                if (string.Equals(Kinds[i], kind, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>Which creatures may start with a permanent status.</summary>
    public sealed class InnateSpawnRule
    {
        public string StatusId { get; set; } = "";
        public double Chance { get; set; } = 0.03;
        public double EliteChance { get; set; } = 0.10;
        public bool Elites { get; set; }
        public List<string> Templates { get; set; } = new List<string>();
        public List<string> ExcludedTemplates { get; set; } = new List<string>();
    }

    public sealed class ModifierCatalog
    {
        public int MaxCreature { get; set; } = 1;
        public int MaxItem { get; set; } = 1;
        public int MaxChest { get; set; } = 1;
        public double CreatureNoneChance { get; set; } = 0.90;
        public double ItemNoneChance { get; set; } = 0.90;
        public double ChestNoneChance { get; set; } = 0.90;
        public double GeneratedItemNameChance { get; set; } = 0.05;
        /// <summary>Modifiers that represent conditions and should not be assigned randomly at spawn.</summary>
        public List<string> ExcludedAtSpawn { get; set; } = DefaultExcluded();
        public List<InnateSpawnRule> InnateRules { get; set; } = DefaultInnateRules();

        public static List<string> DefaultExcluded() => new List<string>
        {
            "starving", "enraged", "wounded", "weakened", "diseased", "poisoned", "cursed", "blessed",
            "item-cursed", "item-blessed", "chest-cursed", "chest-blessed"
        };

        public static List<InnateSpawnRule> DefaultInnateRules() => new List<InnateSpawnRule>
        {
            new InnateSpawnRule
            {
                StatusId = "berserk", Chance = 0.03, EliteChance = 0.10, Elites = true,
                Templates = new List<string> { "orc", "berserker", "ogre", "troll", "minotaur", "patrol-enforcer" },
                ExcludedTemplates = new List<string> { "skeleton", "slime" }
            },
            new InnateSpawnRule
            {
                StatusId = "holy-light", Chance = 0.03, EliteChance = 0.10, Elites = true,
                Templates = new List<string> { "angel", "paladin", "holy-guard", "celestial" },
                ExcludedTemplates = new List<string> { "skeleton", "slime", "goblin", "orc", "berserker" }
            }
        };
        public List<ModifierDef> Modifiers { get; set; } = new List<ModifierDef>();

        public ModifierDef? Find(string id)
        {
            if (Modifiers == null || string.IsNullOrWhiteSpace(id))
            {
                return null;
            }

            for (var i = 0; i < Modifiers.Count; i++)
            {
                if (string.Equals(Modifiers[i].Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    return Modifiers[i];
                }
            }

            return null;
        }

        public string? Validate()
        {
            if (MaxCreature < 0 || MaxItem < 0 || MaxChest < 0)
            {
                return "Modifier max counts cannot be negative.";
            }

            if (!ChanceOk(CreatureNoneChance) || !ChanceOk(ItemNoneChance) || !ChanceOk(ChestNoneChance))
            {
                return "Modifier none chances must be between 0 and 1.";
            }

            if (!ChanceOk(GeneratedItemNameChance))
                return "generatedItemNameChance must be between 0 and 1.";
            if (ExcludedAtSpawn == null) ExcludedAtSpawn = new List<string>();
            if (InnateRules == null) InnateRules = new List<InnateSpawnRule>();
            foreach (var rule in InnateRules)
            {
                if (rule == null || string.IsNullOrWhiteSpace(rule.StatusId) ||
                    !ChanceOk(rule.Chance) || !ChanceOk(rule.EliteChance))
                    return "Each innate rule needs a status id and chances between 0 and 1.";
                if (rule.StatusId.StartsWith("food:", StringComparison.OrdinalIgnoreCase))
                    return "Food statuses cannot be innate.";
                if (rule.Templates == null) rule.Templates = new List<string>();
                if (rule.ExcludedTemplates == null) rule.ExcludedTemplates = new List<string>();
            }

            if (Modifiers == null)
            {
                Modifiers = new List<ModifierDef>();
            }

            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < Modifiers.Count; i++)
            {
                var mod = Modifiers[i];
                if (string.IsNullOrWhiteSpace(mod.Id) || string.IsNullOrWhiteSpace(mod.En) || string.IsNullOrWhiteSpace(mod.Zh))
                {
                    return "Each modifier needs an id, an English name, and a zh-TW name.";
                }

                if (!ids.Add(mod.Id))
                {
                    return "Duplicate modifier id: " + mod.Id;
                }

                if (mod.Weight < 0)
                {
                    return "Modifier " + mod.Id + " weight cannot be negative.";
                }
            }

            return null;
        }

        public static ModifierCatalog CreateDefault()
        {
            var catalog = new ModifierCatalog();
            catalog.Modifiers.Add(Mod("starving", "Starving", "飢餓", "creature", "temper", 12, "common", true, 0.9, 1.05, 0.95));
            catalog.Modifiers.Add(Mod("feral", "Feral", "兇殘", "creature", "temper", 10, "common", false, 1, 1.15, 0.9));
            catalog.Modifiers.Add(Mod("enraged", "Enraged", "暴怒", "creature", "temper", 6, "uncommon", false, 1.05, 1.25, 0.85));
            catalog.Modifiers.Add(Mod("wounded", "Wounded", "負傷", "creature", "vitality", 10, "common", true, 0.7, 0.9, 1));
            catalog.Modifiers.Add(Mod("weakened", "Weakened", "虛弱", "creature", "vitality", 8, "common", true, 0.85, 0.8, 0.85));
            catalog.Modifiers.Add(Mod("veteran", "Veteran", "老練", "creature", "vitality", 5, "uncommon", false, 1.25, 1.15, 1.15));
            catalog.Modifiers.Add(Mod("one-eyed", "One-Eyed", "獨眼", "creature", "eyes", 7, "uncommon", true, 1, 0.95, 1));
            catalog.Modifiers.Add(Mod("diseased", "Diseased", "染病", "creature", "ailment", 6, "uncommon", true, 0.8, 0.9, 0.9, "TODO: disease can spread on hit."));
            catalog.Modifiers.Add(Mod("poisoned", "Poisoned", "中毒", "creature", "ailment", 6, "uncommon", true, 0.85, 0.9, 1, "TODO: poison damage over time."));
            catalog.Modifiers.Add(Mod("cursed", "Cursed", "詛咒", "creature", "blessing", 5, "rare", true, 1.1, 1.2, 0.8));
            catalog.Modifiers.Add(Mod("blessed", "Blessed", "祝福", "creature", "blessing", 4, "rare", false, 1.15, 1.1, 1.2));

            catalog.Modifiers.Add(ItemMod("chipped", "Chipped", "有缺口的", "condition", 12, "common", true, -1, 0, 1, 0.8, 0.7));
            catalog.Modifiers.Add(ItemMod("broken", "Broken", "破損的", "condition", 6, "uncommon", true, -2, -1, 1, 0.4, 0.3));
            catalog.Modifiers.Add(ItemMod("rotten", "Rotten", "腐爛的", "condition", 8, "common", true, 0, 0, 0.5, 0.4, 0.4));
            catalog.Modifiers.Add(ItemMod("bloodstained", "Bloodstained", "染血的", "stain", 9, "common", true, 0, 0, 1, 0.9, 0.9, "TODO: bloodstained gear may unsettle NPCs."));
            catalog.Modifiers.Add(ItemMod("rusty", "Rusty", "生鏽的", "edge", 10, "common", true, -1, 0, 1, 0.7, 0.6));
            catalog.Modifiers.Add(ItemMod("sharp", "Sharp", "鋒利的", "edge", 7, "uncommon", false, 1, 0, 1, 1.3, 1.1));
            catalog.Modifiers.Add(ItemMod("item-cursed", "Cursed", "詛咒", "blessing", 4, "rare", true, -1, -1, 0.8, 0.6, 0.8));
            catalog.Modifiers.Add(ItemMod("item-blessed", "Blessed", "祝福", "blessing", 3, "rare", false, 1, 1, 1.2, 1.5, 1.2));

            catalog.Modifiers.Add(ChestMod("dusty", "Dusty", "塵封的", "age", 14, "common", false, 1, 0, false, ""));
            catalog.Modifiers.Add(ChestMod("ancient", "Ancient", "古老的", "age", 6, "uncommon", false, 1.2, 1, false, ""));
            catalog.Modifiers.Add(ChestMod("iron", "Iron", "鐵製", "material", 8, "common", false, 1.1, 0, false, ""));
            catalog.Modifiers.Add(ChestMod("wooden", "Wooden", "木製", "material", 8, "common", false, 0.9, 0, false, ""));
            catalog.Modifiers.Add(ChestMod("chest-cursed", "Cursed", "詛咒", "blessing", 5, "rare", true, 0.8, -1, false, ""));
            catalog.Modifiers.Add(ChestMod("chest-blessed", "Blessed", "祝福", "blessing", 3, "rare", false, 1.3, 1, false, ""));
            var locked = ChestMod("locked", "Locked", "上鎖的", "security", 7, "uncommon", true, 1, 0, true, "iron-key");
            catalog.Modifiers.Add(locked);
            var trapped = ChestMod("trapped", "Trapped", "有陷阱的", "trap", 5, "uncommon", true, 1, 0, false, "");
            trapped.TrapDamage = 4;
            trapped.Hidden = true;
            catalog.Modifiers.Add(trapped);
            return catalog;
        }

        private static bool ChanceOk(double value)
        {
            return value >= 0 && value <= 1;
        }

        private static ModifierDef Mod(string id, string en, string zh, string kind, string group, int weight, string rarity, bool negative, double hp, double atk, double def, string todo = "")
        {
            return new ModifierDef
            {
                Id = id, En = en, Zh = zh, Kinds = new List<string> { kind }, Group = group,
                Weight = weight, Rarity = rarity, Negative = negative, HpMul = hp, AtkMul = atk, DefMul = def, Todo = todo
            };
        }

        private static ModifierDef ItemMod(string id, string en, string zh, string group, int weight, string rarity, bool negative, int atk, int def, double heal, double value, double durability, string todo = "")
        {
            return new ModifierDef
            {
                Id = id, En = en, Zh = zh, Kinds = new List<string> { "item" }, Group = group,
                Weight = weight, Rarity = rarity, Negative = negative,
                ItemAtkDelta = atk, ItemDefDelta = def, ItemHealMul = heal, ValueMul = value, DurabilityMul = durability, Todo = todo
            };
        }

        private static ModifierDef ChestMod(string id, string en, string zh, string group, int weight, string rarity, bool negative, double goldMul, int lootQuality, bool locked, string unlock)
        {
            return new ModifierDef
            {
                Id = id, En = en, Zh = zh, Kinds = new List<string> { "chest" }, Group = group,
                Weight = weight, Rarity = rarity, Negative = negative, GoldMul = goldMul, LootQuality = lootQuality,
                Locked = locked, UnlockItem = unlock
            };
        }
    }
}
