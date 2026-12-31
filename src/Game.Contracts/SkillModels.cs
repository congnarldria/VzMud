using System;
using System.Collections.Generic;

namespace Game.Core
{
    /// <summary>One anomaly skill rarity. Names are separate from item quality words.</summary>
    public sealed class SkillRarityDef
    {
        public string Id { get; set; } = "";
        public int Rank { get; set; }
        public string En { get; set; } = "";
        public string Zh { get; set; } = "";
        public int Weight { get; set; } = 1;
        public double ScoreMin { get; set; }
        public double ScoreMax { get; set; }
    }

    /// <summary>One executable anomaly skill.</summary>
    public sealed class SkillDef
    {
        public string Id { get; set; } = "";
        public string En { get; set; } = "";
        public string Zh { get; set; } = "";
        public string DescriptionEn { get; set; } = "";
        public string DescriptionZh { get; set; } = "";
        public string Rarity { get; set; } = "common";
        public string Trigger { get; set; } = "onHit";
        public string Effect { get; set; } = "damage";
        public string DamageType { get; set; } = "physical";
        public double Chance { get; set; } = 0.2;
        public double Magnitude { get; set; } = 1;
        public int DurationMs { get; set; }
        public int CooldownMs { get; set; }
        public string StatusId { get; set; } = "";
        public int Weight { get; set; } = 10;
    }

    /// <summary>
    /// Skill table, rarity bands, and the power-score formula inputs.
    /// score = chance * magnitude * triggerUptime * effectWeight.
    /// </summary>
    public sealed class SkillCatalog
    {
        public string PowerFormula { get; set; } = "chance * magnitude * triggerUptime * effectWeight";
        public List<SkillRarityDef> Rarities { get; set; } = new List<SkillRarityDef>();
        public Dictionary<string, double> TriggerUptime { get; set; } = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, double> EffectWeight { get; set; } = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        public List<SkillDef> Skills { get; set; } = new List<SkillDef>();

        public static readonly string[] Triggers =
        {
            "onHit", "onHurt", "onKill", "onCrit", "onLowHp", "onRoomEnter", "onHeartbeat", "onUse"
        };

        public static readonly string[] Effects =
        {
            "damage", "heal", "lifesteal", "shield", "buff", "debuff", "status", "gold", "loot", "xp",
            "summon", "teleport", "extraAttack", "reflect", "dodge", "mana", "cosmetic", "chain", "area"
        };

        public SkillDef? Find(string id)
        {
            if (Skills == null || string.IsNullOrWhiteSpace(id))
            {
                return null;
            }

            for (var i = 0; i < Skills.Count; i++)
            {
                if (string.Equals(Skills[i].Id, id, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(Skills[i].En, id, StringComparison.OrdinalIgnoreCase))
                {
                    return Skills[i];
                }
            }

            return null;
        }

        public SkillRarityDef? FindRarity(string id)
        {
            if (Rarities == null || string.IsNullOrWhiteSpace(id))
            {
                return null;
            }

            for (var i = 0; i < Rarities.Count; i++)
            {
                if (string.Equals(Rarities[i].Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    return Rarities[i];
                }
            }

            return null;
        }

        public double Uptime(string trigger)
        {
            double value;
            if (TriggerUptime != null && TriggerUptime.TryGetValue(trigger ?? "", out value) && value > 0)
            {
                return value;
            }

            return 1;
        }

        public double WeightOf(string effect)
        {
            double value;
            if (EffectWeight != null && EffectWeight.TryGetValue(effect ?? "", out value) && value > 0)
            {
                return value;
            }

            return 1;
        }

        public double Score(SkillDef skill)
        {
            if (skill == null)
            {
                return 0;
            }

            return skill.Chance * skill.Magnitude * Uptime(skill.Trigger) * WeightOf(skill.Effect);
        }

        public string? Validate()
        {
            if (Skills == null) Skills = new List<SkillDef>();
            if (Rarities == null) Rarities = new List<SkillRarityDef>();
            if (TriggerUptime == null) TriggerUptime = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            if (EffectWeight == null) EffectWeight = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

            if (string.IsNullOrWhiteSpace(PowerFormula))
            {
                return "skills powerFormula is required.";
            }

            var rarityIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < Rarities.Count; i++)
            {
                var rarity = Rarities[i];
                if (string.IsNullOrWhiteSpace(rarity.Id) || string.IsNullOrWhiteSpace(rarity.En) || string.IsNullOrWhiteSpace(rarity.Zh))
                {
                    return "Each skill rarity needs an id, an English name, and a zh-TW name.";
                }

                if (!rarityIds.Add(rarity.Id))
                {
                    return "Duplicate skill rarity id: " + rarity.Id;
                }

                if (rarity.Weight < 1 || rarity.ScoreMax < rarity.ScoreMin)
                {
                    return "Skill rarity " + rarity.Id + " has an invalid weight or score band.";
                }
            }

            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var zhNames = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < Skills.Count; i++)
            {
                var skill = Skills[i];
                if (string.IsNullOrWhiteSpace(skill.Id) || string.IsNullOrWhiteSpace(skill.En) || string.IsNullOrWhiteSpace(skill.Zh))
                {
                    return "Each skill needs an id, an English name, and a zh-TW name.";
                }

                if (string.IsNullOrWhiteSpace(skill.DescriptionEn) || string.IsNullOrWhiteSpace(skill.DescriptionZh))
                {
                    return "Skill " + skill.Id + " needs English and zh-TW descriptions.";
                }

                if (!ids.Add(skill.Id) || !names.Add(skill.En) || !zhNames.Add(skill.Zh))
                {
                    return "Duplicate skill id or name: " + skill.Id;
                }

                if (!Known(Triggers, skill.Trigger) || !Known(Effects, skill.Effect))
                {
                    return "Skill " + skill.Id + " has an unknown trigger or effect.";
                }

                if (skill.Chance < 0 || skill.Chance > 1 || skill.Magnitude < 0 || skill.Weight < 0)
                {
                    return "Skill " + skill.Id + " has an invalid chance, magnitude, or weight.";
                }

                if (Rarities.Count > 0)
                {
                    var rarity = FindRarity(skill.Rarity);
                    if (rarity == null)
                    {
                        return "Skill " + skill.Id + " uses unknown rarity " + skill.Rarity + ".";
                    }

                    var score = Score(skill);
                    if (score + 0.0001 < rarity.ScoreMin || score - 0.0001 > rarity.ScoreMax)
                    {
                        return "Skill " + skill.Id + " power score is outside the " + rarity.Id + " band.";
                    }
                }
            }

            return null;
        }

        public static SkillCatalog CreateDefault()
        {
            var catalog = new SkillCatalog();
            FillFormula(catalog);
            catalog.Skills.Add(Make("ashen-spark", "Ashen Spark", "灰燼火花", "common", "onHit", "damage", 0.25, ScoreMagnitude(catalog, "common", 0.25, "onHit", "damage")));
            return catalog;
        }

        public static void FillFormula(SkillCatalog catalog)
        {
            catalog.PowerFormula = "chance * magnitude * triggerUptime * effectWeight";
            catalog.Rarities = DefaultRarities();
            catalog.TriggerUptime = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
            {
                ["onHit"] = 8, ["onHurt"] = 8, ["onKill"] = 1, ["onCrit"] = 2,
                ["onLowHp"] = 2, ["onRoomEnter"] = 3, ["onHeartbeat"] = 10, ["onUse"] = 2
            };
            catalog.EffectWeight = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
            {
                ["damage"] = 1.0, ["heal"] = 0.9, ["lifesteal"] = 1.0, ["shield"] = 0.8, ["buff"] = 0.7,
                ["debuff"] = 0.7, ["status"] = 0.7, ["gold"] = 0.5, ["loot"] = 0.6, ["xp"] = 0.5,
                ["summon"] = 1.1, ["teleport"] = 0.6, ["extraAttack"] = 1.2, ["reflect"] = 0.9, ["dodge"] = 0.8,
                ["mana"] = 0.4, ["cosmetic"] = 0.3, ["chain"] = 1.1, ["area"] = 1.15
            };
        }

        public static List<SkillRarityDef> DefaultRarities()
        {
            return new List<SkillRarityDef>
            {
                Rarity("common", 1, "Common", "常見", 512, 5.0, 6.0),
                Rarity("uncommon", 2, "Uncommon", "少見", 256, 5.2, 6.4),
                Rarity("rare", 3, "Rare", "稀有", 128, 5.5, 7.0),
                Rarity("scarce", 4, "Scarce", "稀缺", 64, 8.0, 11.0),
                Rarity("precious", 5, "Precious", "珍貴", 32, 12.0, 16.0),
                Rarity("arcane", 6, "Arcane", "奧秘", 16, 17.0, 23.0),
                Rarity("forbidden", 7, "Forbidden", "禁忌", 8, 24.0, 32.0),
                Rarity("primordial", 8, "Primordial", "太古", 4, 33.0, 44.0),
                Rarity("cosmic", 9, "Cosmic", "宇宙", 2, 45.0, 60.0),
                Rarity("singular", 10, "Singular", "唯一", 1, 62.0, 90.0)
            };
        }

        private static double ScoreMagnitude(SkillCatalog catalog, string rarityId, double chance, string trigger, string effect)
        {
            var rarity = catalog.FindRarity(rarityId)!;
            var target = (rarity.ScoreMin + rarity.ScoreMax) / 2.0;
            return target / (chance * catalog.Uptime(trigger) * catalog.WeightOf(effect));
        }

        private static SkillDef Make(string id, string en, string zh, string rarity, string trigger, string effect, double chance, double magnitude)
        {
            return new SkillDef
            {
                Id = id,
                En = en,
                Zh = zh,
                DescriptionEn = en + " can trigger on a hit and deal damage.",
                DescriptionZh = zh + "可在命中時觸發並造成傷害。",
                Rarity = rarity,
                Trigger = trigger,
                Effect = effect,
                Chance = chance,
                Magnitude = magnitude,
                Weight = 10
            };
        }

        private static SkillRarityDef Rarity(string id, int rank, string en, string zh, int weight, double min, double max)
        {
            return new SkillRarityDef { Id = id, Rank = rank, En = en, Zh = zh, Weight = weight, ScoreMin = min, ScoreMax = max };
        }

        private static bool Known(string[] allowed, string value)
        {
            for (var i = 0; i < allowed.Length; i++)
            {
                if (string.Equals(allowed[i], value, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
