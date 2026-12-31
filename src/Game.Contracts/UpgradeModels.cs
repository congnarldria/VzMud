using System;
using System.Collections.Generic;

namespace Game.Core
{
    /// <summary>
    /// +N upgrade rules. MaxLevel null means no gameplay cap.
    /// ChanceByLevel is optional; levels past the table use DefaultChance.
    /// </summary>
    public sealed class UpgradeCatalog
    {
        public int? MaxLevel { get; set; }
        public double DefaultChance { get; set; } = 0.30;
        public int WeaponAtkPerLevel { get; set; } = 1;
        public int ArmorDefPerLevel { get; set; } = 1;
        public bool DropLevelOnFail { get; set; } = true;
        public bool BreakOnFail { get; set; }
        public double GradeStep { get; set; } = 0.10;
        public double MinChance { get; set; } = 0.05;
        public double MaxChance { get; set; } = 0.95;
        public double AnomalyChanceMin { get; set; } = 0.02;
        public double AnomalyChanceMax { get; set; } = 0.03;
        public string AnomalyEn { get; set; } = "Anomaly";
        public string AnomalyZh { get; set; } = "奇葩";
        public string WarpedEn { get; set; } = "Warped";
        public string WarpedZh { get; set; } = "扭曲";
        public int RescueBaseFee { get; set; } = 20;
        public int RescuePerGrade { get; set; } = 10;
        public int RescuePerLevel { get; set; } = 5;
        public int AnomalySkillMin { get; set; } = 1;
        public int AnomalySkillMax { get; set; } = 2;
        public int AnomalyOneLineWeight { get; set; } = 50;
        public int AnomalySeveralWeight { get; set; } = 35;
        public int AnomalyAllWeight { get; set; } = 5;
        public double AnomalyPasserbyChance { get; set; } = 0.35;
        public Dictionary<string, double> ChanceByLevel { get; set; } =
            new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Internal safety ceiling only. Not a gameplay maximum.</summary>
        public const int TechnicalLevelLimit = 1000000;

        /// <summary>Internal safety ceiling for derived item stats.</summary>
        public const int TechnicalStatLimit = 1000000;

        public double ChanceForTargetLevel(int targetLevel)
        {
            if (ChanceByLevel != null)
            {
                double listed;
                if (ChanceByLevel.TryGetValue(targetLevel.ToString(), out listed))
                {
                    return listed;
                }
            }

            return DefaultChance;
        }

        /// <summary>
        /// Same grade uses the level chance. Each grade the scroll is above the item adds GradeStep;
        /// each grade below subtracts it. The result is clamped to MinChance..MaxChance.
        /// </summary>
        public double ChanceForGrades(int targetLevel, int scrollRank, int itemRank)
        {
            var chance = ChanceForTargetLevel(targetLevel) + (scrollRank - itemRank) * GradeStep;
            if (chance < MinChance)
            {
                return MinChance;
            }

            if (chance > MaxChance)
            {
                return MaxChance;
            }

            return chance;
        }

        public bool AtCap(int level)
        {
            if (level >= TechnicalLevelLimit)
            {
                return true;
            }

            return MaxLevel.HasValue && level >= MaxLevel.Value;
        }

        public string? Validate()
        {
            if (MaxLevel.HasValue && MaxLevel.Value < 0)
            {
                return "upgrade maxLevel cannot be negative.";
            }

            if (DefaultChance < 0 || DefaultChance > 1)
            {
                return "upgrade defaultChance must be between 0 and 1.";
            }

            if (GradeStep < 0 || MinChance < 0 || MaxChance > 1 || MinChance > MaxChance)
            {
                return "Upgrade grade step and chance clamp are invalid.";
            }

            if (AnomalyChanceMin < 0 || AnomalyChanceMax > 1 || AnomalyChanceMin > AnomalyChanceMax)
            {
                return "Anomaly chance range must stay between 0 and 1.";
            }

            if (string.IsNullOrWhiteSpace(AnomalyEn) || string.IsNullOrWhiteSpace(AnomalyZh))
            {
                return "Anomaly labels need both English and zh-TW text.";
            }

            if (RescueBaseFee < 0 || RescuePerGrade < 0 || RescuePerLevel < 0 || AnomalySkillMin < 1 || AnomalySkillMax < AnomalySkillMin)
            {
                return "Rescue fee or anomaly skill counts are invalid.";
            }

            if (AnomalyOneLineWeight < 0 || AnomalySeveralWeight < 0 || AnomalyAllWeight < 0 ||
                AnomalyOneLineWeight + AnomalySeveralWeight + AnomalyAllWeight <= 0 ||
                AnomalyPasserbyChance < 0 || AnomalyPasserbyChance > 1)
            {
                return "Anomaly class-restriction weights are invalid.";
            }

            if (WeaponAtkPerLevel < 0 || ArmorDefPerLevel < 0)
            {
                return "Upgrade stat bonuses cannot be negative.";
            }

            if (ChanceByLevel == null)
            {
                ChanceByLevel = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            }

            foreach (var pair in ChanceByLevel)
            {
                int level;
                if (!int.TryParse(pair.Key, out level) || level < 1)
                {
                    return "Upgrade chance keys must be target levels starting at 1.";
                }

                if (pair.Value < 0 || pair.Value > 1)
                {
                    return "Upgrade chance for level " + pair.Key + " must be between 0 and 1.";
                }
            }

            return null;
        }

        public static UpgradeCatalog CreateDefault()
        {
            return new UpgradeCatalog();
        }

        public static int ClampStat(long value)
        {
            if (value < 0)
            {
                return 0;
            }

            if (value > TechnicalStatLimit)
            {
                return TechnicalStatLimit;
            }

            return (int)value;
        }

        public double RollAnomalyChance(Random rng)
        {
            if (rng == null || AnomalyChanceMax <= AnomalyChanceMin)
            {
                return AnomalyChanceMin;
            }

            return AnomalyChanceMin + rng.NextDouble() * (AnomalyChanceMax - AnomalyChanceMin);
        }

        public List<string> RollAnomalyClasses(Random rng, ClassCatalog classes)
        {
            var picked = new List<string>();
            var lines = new List<string>();
            if (classes != null && classes.Classes != null)
            {
                for (var i = 0; i < classes.Classes.Count; i++)
                {
                    var cls = classes.Classes[i];
                    if (cls.Tier == 1 || string.Equals(cls.Path, "base", StringComparison.OrdinalIgnoreCase))
                    {
                        lines.Add(cls.Id + "-line");
                    }
                }
            }

            if (lines.Count == 0)
            {
                lines.Add("warrior-line");
                lines.Add("mage-line");
                lines.Add("rogue-line");
                lines.Add("cleric-line");
            }

            var total = Math.Max(1, AnomalyOneLineWeight + AnomalySeveralWeight + AnomalyAllWeight);
            var roll = rng == null ? 0 : rng.Next(total);
            var take = 1;
            if (roll >= AnomalyOneLineWeight + AnomalySeveralWeight)
            {
                take = lines.Count;
            }
            else if (roll >= AnomalyOneLineWeight)
            {
                take = Math.Min(lines.Count, 2 + (rng == null ? 0 : rng.Next(Math.Max(1, lines.Count - 1))));
                if (take >= lines.Count)
                {
                    take = Math.Max(2, lines.Count - 1);
                }
            }

            var pool = new List<string>(lines);
            while (picked.Count < take && pool.Count > 0)
            {
                var index = rng == null ? 0 : rng.Next(pool.Count);
                picked.Add(pool[index]);
                pool.RemoveAt(index);
            }

            if (rng != null && rng.NextDouble() < AnomalyPasserbyChance)
            {
                picked.Add("passerby");
            }

            if (picked.Count == 0)
            {
                picked.Add(lines[0]);
            }

            return picked;
        }

        public int RescueFee(int gradeRank, int upgradeLevel)
        {
            var fee = (long)RescueBaseFee + (long)Math.Max(0, gradeRank) * RescuePerGrade + (long)Math.Max(0, upgradeLevel) * RescuePerLevel;
            return UpgradeCatalog.ClampStat(fee);
        }

        public static int ClampLevel(long value)
        {
            if (value < 0)
            {
                return 0;
            }

            if (value > TechnicalLevelLimit)
            {
                return TechnicalLevelLimit;
            }

            return (int)value;
        }
    }
}
