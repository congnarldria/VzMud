using System;
using System.Collections.Generic;

namespace Game.Core
{
    /// <summary>One character attribute. Short labels are shown in score.</summary>
    public sealed class AttributeDef
    {
        public string Id { get; set; } = "";
        public string En { get; set; } = "";
        public string Zh { get; set; } = "";
        public string NameEn { get; set; } = "";
        public string NameZh { get; set; } = "";
    }

    /// <summary>Class that was active when the character reached one level. Death reverse-rolls with this class.</summary>
    public sealed class LevelGainRecord
    {
        public int Level { get; set; }
        public string ClassId { get; set; } = "";
    }

    /// <summary>One playable class. Growth chances are per-point success rates.</summary>
    public sealed class ClassDef
    {
        public string Id { get; set; } = "";
        public string En { get; set; } = "";
        public string Zh { get; set; } = "";
        public string TrainerId { get; set; } = "";
        public string Room { get; set; } = "";
        public Dictionary<string, int> Start { get; set; } = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, double> Growth { get; set; } = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Independent growth rolls per attribute. Each success adds 1, so the cap equals this value.</summary>
        public int MaxGainPerLevel { get; set; } = 5;
        /// <summary>Special sight grants (trapSight, magicSight, holySight, secretSight) with detection radius.</summary>
        public List<SightGrant> Sights { get; set; } = new List<SightGrant>();
        public List<ClassSkillSlot> LearnableSkills { get; set; } = new List<ClassSkillSlot>();
        public List<string> InnatePassives { get; set; } = new List<string>();
        public bool IsNpcClass { get; set; }
        public bool Permanent { get; set; }
        public int RequiredLevel { get; set; } = 1;
        public int RequiredGold { get; set; }
        public int HpPerLevel { get; set; } = 4;
        public int ManaPerLevel { get; set; } = 1;
        public int AtkPerLevel { get; set; } = 1;
        public int DefPerLevel { get; set; } = 1;
        /// <summary>0 for Passerby, 1 for a base class, then 30, 60, or 90.</summary>
        public int Tier { get; set; }
        public string ParentId { get; set; } = "";
        public string RootId { get; set; } = "";
        /// <summary>passerby, base, specialist, or balanced.</summary>
        public string Path { get; set; } = "";
        public string AdvanceSpecialist { get; set; } = "";
        public string AdvanceBalanced { get; set; } = "";
    }

    /// <summary>Equip requirement scaling. +N and Anomaly do not change requirements unless flagged.</summary>
    public sealed class RequirementRules
    {
        public int WeaponLevelBase { get; set; } = 1;
        public int ArmorLevelBase { get; set; } = 1;
        public int LevelPerQuality { get; set; } = 1;
        public int AttrBase { get; set; } = 6;
        public int AttrPerQuality { get; set; } = 1;
        public int AttrPerBaseStat { get; set; } = 1;
        public bool UpgradeChangesRequirements { get; set; }
        public bool AnomalyChangesRequirements { get; set; }
        public int GemMinLevel { get; set; } = 1;
        public int ScrollMinLevel { get; set; } = 1;
    }

    /// <summary>Classes, attributes, level cap, and growth rolls. Loaded from content/classes.json.</summary>
    public sealed class ClassCatalog
    {
        public int LevelCap { get; set; } = 99;
        public string DefaultClass { get; set; } = "passerby";
        public int GrowthRolls { get; set; } = 5;
        public int GrowthMax { get; set; } = 5;
        public int ChangeMinLevel { get; set; } = 5;
        public int ChangeGold { get; set; } = 50;
        public bool FirstJoinFree { get; set; } = true;
        public int AdvanceGold { get; set; }
        public List<int> AdvanceLevels { get; set; } = new List<int> { 30, 60, 90 };
        public double TierGainMul { get; set; } = 1.05;
        public int DeathLevelLoss { get; set; } = 1;
        public double DeathLevelPercent { get; set; }
        public int DeathMinLevel { get; set; } = 1;
        public List<AttributeDef> Attributes { get; set; } = new List<AttributeDef>();
        public List<ClassDef> Classes { get; set; } = new List<ClassDef>();
        public RequirementRules Requirements { get; set; } = new RequirementRules();

        public AttributeDef? FindAttribute(string id)
        {
            return Find(Attributes, CharacterStats.NormalizeId(id), a => CharacterStats.NormalizeId(a.Id));
        }

        public ClassDef? FindClass(string id)
        {
            if (Classes == null || string.IsNullOrWhiteSpace(id))
            {
                return null;
            }

            for (var i = 0; i < Classes.Count; i++)
            {
                var c = Classes[i];
                if (string.Equals(c.Id, id, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(c.En, id, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(c.Zh, id, StringComparison.OrdinalIgnoreCase))
                {
                    return c;
                }
            }

            return null;
        }

        public ClassDef Default()
        {
            return FindClass(DefaultClass) ?? (Classes.Count > 0 ? Classes[0] : new ClassDef { Id = "passerby", En = "Passerby", Zh = "路人" });
        }

        public double GrowthChance(ClassDef cls, string attr)
        {
            double value;
            if (cls != null && CharacterStats.TryGetValue(cls.Growth, attr, out value))
            {
                if (value < 0) return 0;
                if (value > 1) return 1;
                return value;
            }

            return 0;
        }

        public int StartValue(ClassDef cls, string attr)
        {
            int value;
            if (cls != null && CharacterStats.TryGetValue(cls.Start, attr, out value) && value > 0)
            {
                return value;
            }

            return 8;
        }

        /// <summary>
        /// Rolls MaxGainPerLevel independent checks at the class chance for that attribute.
        /// Expected gain is maxGainPerLevel times p. Passerby uses 10 low-chance rolls.
        /// </summary>
        public int RollGain(Random rng, ClassDef cls, string attr)
        {
            var rolls = cls != null && cls.MaxGainPerLevel > 0 ? cls.MaxGainPerLevel : Math.Max(1, GrowthRolls);
            var chance = GrowthChance(cls, attr);
            var gain = 0;
            for (var i = 0; i < rolls; i++)
            {
                if (rng != null && rng.NextDouble() < chance)
                {
                    gain++;
                }
            }

            return gain;
        }

        public double ExpectedGain(ClassDef cls, string attr)
        {
            var rolls = cls != null && cls.MaxGainPerLevel > 0 ? cls.MaxGainPerLevel : Math.Max(1, GrowthRolls);
            return rolls * GrowthChance(cls, attr);
        }

        public double ExpectedTotal(ClassDef cls)
        {
            var total = 0.0;
            if (Attributes == null)
            {
                return total;
            }

            for (var i = 0; i < Attributes.Count; i++)
            {
                total += ExpectedGain(cls, Attributes[i].Id);
            }

            return total;
        }

        public double BaseClassExpectedTotal()
        {
            var sum = 0.0;
            var count = 0;
            if (Classes == null)
            {
                return 0;
            }

            for (var i = 0; i < Classes.Count; i++)
            {
                var cls = Classes[i];
                if (!cls.IsNpcClass && (cls.Tier == 1 || string.Equals(cls.Path, "base", StringComparison.OrdinalIgnoreCase)))
                {
                    sum += ExpectedTotal(cls);
                    count++;
                }
            }

            return count == 0 ? 0 : sum / count;
        }

        /// <summary>
        /// Passerby uses one flat chance so its expected total gain matches the base classes.
        /// It keeps maxGainPerLevel rolls and does not receive the advanced-tier increase.
        /// </summary>
        public void MatchPasserbyChance()
        {
            var passerby = FindClass(DefaultClass);
            if (passerby == null || Attributes == null || Attributes.Count == 0)
            {
                return;
            }

            var rolls = Math.Max(1, passerby.MaxGainPerLevel) * Attributes.Count;
            var chance = BaseClassExpectedTotal() / rolls;
            if (chance < 0) chance = 0;
            if (chance > 1) chance = 1;
            if (passerby.Growth == null)
            {
                passerby.Growth = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            }

            for (var i = 0; i < Attributes.Count; i++)
            {
                passerby.Growth[Attributes[i].Id] = chance;
            }
        }

        private void NormalizeAttributes()
        {
            if (Attributes != null)
            {
                var hasLegacy = false;
                AttributeDef? canonical = null;
                foreach (var attr in Attributes)
                {
                    if (attr == null)
                    {
                        continue;
                    }

                    var raw = (attr.Id ?? "").Trim();
                    if (string.Equals(raw, CharacterStats.LegacyIntelligenceId, StringComparison.OrdinalIgnoreCase))
                    {
                        hasLegacy = true;
                    }
                    else if (string.Equals(raw, CharacterStats.IntelligenceId, StringComparison.OrdinalIgnoreCase) && canonical == null)
                    {
                        canonical = attr;
                    }
                }

                for (var i = 0; i < Attributes.Count; i++)
                {
                    var attr = Attributes[i];
                    if (attr == null)
                    {
                        continue;
                    }

                    var raw = (attr.Id ?? "").Trim();
                    var legacy = string.Equals(raw, CharacterStats.LegacyIntelligenceId, StringComparison.OrdinalIgnoreCase);
                    if (hasLegacy && canonical != null && legacy)
                    {
                        Attributes.RemoveAt(i);
                        i--;
                        continue;
                    }

                    if (attr.Id != null && (legacy || Array.IndexOf(CharacterStats.AttrIds, CharacterStats.NormalizeId(attr.Id)) >= 0))
                    {
                        attr.Id = CharacterStats.NormalizeId(attr.Id);
                    }
                }
            }

            if (Classes != null)
            {
                foreach (var cls in Classes)
                {
                    if (cls.Start != null) cls.Start = CharacterStats.NormalizeValues(cls.Start);
                    if (cls.Growth != null) cls.Growth = CharacterStats.NormalizeValues(cls.Growth);
                }
            }
        }

        public void Normalize()
        {
            NormalizeAttributes();
            if (Classes == null)
            {
                return;
            }

            for (var i = 0; i < Classes.Count; i++)
            {
                var cls = Classes[i];
                if (string.IsNullOrWhiteSpace(cls.RootId))
                {
                    cls.RootId = string.IsNullOrWhiteSpace(cls.ParentId) ? cls.Id : cls.ParentId;
                }

                if (string.IsNullOrWhiteSpace(cls.Path))
                {
                    cls.Path = string.Equals(cls.Id, DefaultClass, StringComparison.OrdinalIgnoreCase) ? "passerby" : "base";
                }

                if (cls.Tier <= 0)
                {
                    cls.Tier = string.Equals(cls.Path, "passerby", StringComparison.OrdinalIgnoreCase) ? 0 : 1;
                }
            }

            MatchPasserbyChance();
        }

        public bool Allows(Character? character, Item? item)
        {
            if (item == null || item.Classes == null || item.Classes.Count == 0)
            {
                return true;
            }

            var classId = character != null ? character.ClassId : DefaultClass;
            var cls = FindClass(classId) ?? Default();
            var passerby = string.Equals(cls.Id, DefaultClass, StringComparison.OrdinalIgnoreCase);
            for (var i = 0; i < item.Classes.Count; i++)
            {
                var token = (item.Classes[i] ?? "").Trim();
                if (token.Length == 0)
                {
                    continue;
                }

                if (string.Equals(token, "passerby", StringComparison.OrdinalIgnoreCase) && passerby)
                {
                    return true;
                }

                if (passerby)
                {
                    continue;
                }

                if (token.EndsWith("-line", StringComparison.OrdinalIgnoreCase))
                {
                    var root = token.Substring(0, token.Length - 5);
                    var clsRoot = string.IsNullOrWhiteSpace(cls.RootId) ? cls.Id : cls.RootId;
                    if (string.Equals(clsRoot, root, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(cls.Id, root, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
                else if (string.Equals(cls.Id, token, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        public string RestrictionText(Item item, string lang)
        {
            if (item == null || item.Classes == null || item.Classes.Count == 0)
            {
                return "";
            }

            var parts = new List<string>();
            for (var i = 0; i < item.Classes.Count; i++)
            {
                var token = item.Classes[i] ?? "";
                if (token.EndsWith("-line", StringComparison.OrdinalIgnoreCase))
                {
                    var root = FindClass(token.Substring(0, token.Length - 5));
                    var name = root == null ? token : (Loc.IsChinese(lang) ? root.Zh : root.En);
                    parts.Add(Loc.F(lang, "class.line", name));
                }
                else
                {
                    var cls = FindClass(token);
                    parts.Add(cls == null ? token : (Loc.IsChinese(lang) ? cls.Zh : cls.En));
                }
            }

            return string.Join(", ", parts);
        }

        public string? Validate()
        {
            Normalize();
            if (LevelCap < 1)
            {
                return "levelCap must be at least 1.";
            }

            if (GrowthRolls < 1 || GrowthMax < 0)
            {
                return "growthRolls and growthMax are invalid.";
            }

            if (ChangeMinLevel < 1 || ChangeGold < 0 || AdvanceGold < 0)
            {
                return "Class change level or gold is invalid.";
            }

            if (DeathLevelLoss < 0 || DeathLevelPercent < 0 || DeathLevelPercent > 1 || DeathMinLevel < 1)
            {
                return "Death level loss settings are invalid.";
            }

            if (TierGainMul <= 0)
            {
                return "tierGainMul must be positive.";
            }

            if (AdvanceLevels == null || AdvanceLevels.Count == 0)
            {
                AdvanceLevels = new List<int> { 30, 60, 90 };
            }

            if (Attributes == null) Attributes = new List<AttributeDef>();
            if (Classes == null) Classes = new List<ClassDef>();
            if (Requirements == null) Requirements = new RequirementRules();

            var attrIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < Attributes.Count; i++)
            {
                var attr = Attributes[i];
                if (string.IsNullOrWhiteSpace(attr.Id) || string.IsNullOrWhiteSpace(attr.En) || string.IsNullOrWhiteSpace(attr.Zh) ||
                    string.IsNullOrWhiteSpace(attr.NameEn) || string.IsNullOrWhiteSpace(attr.NameZh))
                {
                    return "Each attribute needs id, short names, and full English and zh-TW names.";
                }

                if (!attrIds.Add(attr.Id))
                {
                    return "Duplicate attribute id: " + attr.Id;
                }
            }

            var classIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < Classes.Count; i++)
            {
                var cls = Classes[i];
                if (string.IsNullOrWhiteSpace(cls.Id) || string.IsNullOrWhiteSpace(cls.En) || string.IsNullOrWhiteSpace(cls.Zh))
                {
                    return "Each class needs an id, an English name, and a zh-TW name.";
                }

                if (!classIds.Add(cls.Id))
                {
                    return "Duplicate class id: " + cls.Id;
                }

                if (cls.Start == null) cls.Start = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                if (cls.Growth == null) cls.Growth = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                if (cls.MaxGainPerLevel < 1)
                {
                    return "Class " + cls.Id + " maxGainPerLevel must be at least 1.";
                }

                foreach (var pair in cls.Growth)
                {
                    if (pair.Value < 0 || pair.Value > 1)
                    {
                        return "Class " + cls.Id + " growth for " + pair.Key + " must be between 0 and 1.";
                    }
                }
            }

            if (FindClass(DefaultClass) == null)
            {
                return "defaultClass is unknown: " + DefaultClass;
            }

            for (var i = 0; i < Classes.Count; i++)
            {
                var cls = Classes[i];
                if (!string.IsNullOrWhiteSpace(cls.ParentId) && FindClass(cls.ParentId) == null)
                {
                    return "Class " + cls.Id + " has unknown parent " + cls.ParentId + ".";
                }

                if (!string.IsNullOrWhiteSpace(cls.AdvanceSpecialist) && FindClass(cls.AdvanceSpecialist) == null)
                {
                    return "Class " + cls.Id + " has unknown specialist advance " + cls.AdvanceSpecialist + ".";
                }

                if (!string.IsNullOrWhiteSpace(cls.AdvanceBalanced) && FindClass(cls.AdvanceBalanced) == null)
                {
                    return "Class " + cls.Id + " has unknown balanced advance " + cls.AdvanceBalanced + ".";
                }
            }

            return null;
        }

        public int NextAdvanceLevel(ClassDef cls)
        {
            if (cls == null || AdvanceLevels == null)
            {
                return 0;
            }

            if (cls.Tier <= 1)
            {
                return AdvanceLevels.Count > 0 ? AdvanceLevels[0] : 30;
            }

            for (var i = 0; i < AdvanceLevels.Count; i++)
            {
                if (cls.Tier < AdvanceLevels[i])
                {
                    return AdvanceLevels[i];
                }
            }

            return 0;
        }

        public bool SameTree(ClassDef? a, ClassDef? b)
        {
            if (a == null || b == null)
            {
                return false;
            }

            var rootA = string.IsNullOrWhiteSpace(a.RootId) ? a.Id : a.RootId;
            var rootB = string.IsNullOrWhiteSpace(b.RootId) ? b.Id : b.RootId;
            return string.Equals(rootA, rootB, StringComparison.OrdinalIgnoreCase);
        }

        public int LevelsLostOnDeath(int level)
        {
            var loss = Math.Max(0, DeathLevelLoss);
            if (DeathLevelPercent > 0)
            {
                loss = Math.Max(loss, (int)Math.Floor(level * DeathLevelPercent));
            }

            var floor = Math.Max(1, DeathMinLevel);
            var next = Math.Max(floor, level - loss);
            return Math.Max(0, level - next);
        }

        public static ClassCatalog CreateDefault()
        {
            var catalog = new ClassCatalog();
            catalog.Attributes.Add(Attr("str", "STR", "力量", "Strength", "力量"));
            catalog.Attributes.Add(Attr("dex", "DEX", "敏捷", "Dexterity", "敏捷"));
            catalog.Attributes.Add(Attr("con", "CON", "體質", "Constitution", "體質"));
            catalog.Attributes.Add(Attr("intel", "INT", "智力", "Intelligence", "智力"));
            catalog.Attributes.Add(Attr("wis", "WIS", "智慧", "Wisdom", "智慧"));
            catalog.Attributes.Add(Attr("luk", "LUK", "幸運", "Luck", "幸運"));

            catalog.Classes.Add(Class("passerby", "Passerby", "路人", "", "", 10,
                8, 8, 8, 8, 8, 8,
                0.06, 0.06, 0.06, 0.06, 0.06, 0.06));
            catalog.Classes.Add(Class("warrior", "Warrior", "戰士", "guildmaster", "hall", 5,
                10, 8, 10, 6, 7, 7,
                0.70, 0.30, 0.65, 0.15, 0.20, 0.25));
            catalog.Classes.Add(Class("mage", "Mage", "法師", "archmage", "tower", 5,
                6, 8, 7, 10, 9, 8,
                0.15, 0.25, 0.25, 0.70, 0.60, 0.30));
            catalog.Classes.Add(Class("rogue", "Rogue", "盜賊", "roguemaster", "alley", 5,
                8, 10, 7, 7, 7, 10,
                0.30, 0.70, 0.25, 0.25, 0.20, 0.65));
            catalog.Classes.Add(Class("cleric", "Cleric", "牧師", "highpriest", "temple", 5,
                7, 7, 9, 8, 10, 8,
                0.25, 0.20, 0.55, 0.40, 0.70, 0.25));
            catalog.Classes.Add(Class("ranger", "Ranger", "遊俠", "rangermaster", "lodge", 5,
                8, 10, 8, 7, 8, 8,
                0.45, 0.60, 0.35, 0.20, 0.30, 0.40));
            catalog.Classes.Add(Class("bard", "Bard", "吟遊詩人", "bardmaster", "stage", 5,
                7, 8, 7, 8, 8, 10,
                0.20, 0.45, 0.25, 0.45, 0.40, 0.55));
            catalog.Normalize();
            return catalog;
        }

        private static AttributeDef Attr(string id, string en, string zh, string nameEn, string nameZh)
        {
            return new AttributeDef { Id = id, En = en, Zh = zh, NameEn = nameEn, NameZh = nameZh };
        }

        private static ClassDef Class(
            string id, string en, string zh, string trainer, string room, int maxGain,
            int str, int dex, int con, int intel, int wis, int luk,
            double gStr, double gDex, double gCon, double gInt, double gWis, double gLuk)
        {
            return new ClassDef
            {
                Id = id,
                En = en,
                Zh = zh,
                TrainerId = trainer,
                Room = room,
                MaxGainPerLevel = maxGain,
                Start = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
                {
                    ["str"] = str, ["dex"] = dex, ["con"] = con, ["intel"] = intel, ["wis"] = wis, ["luk"] = luk
                },
                Growth = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
                {
                    ["str"] = gStr, ["dex"] = gDex, ["con"] = gCon, ["intel"] = gInt, ["wis"] = gWis, ["luk"] = gLuk
                }
            };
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
    }

    /// <summary>Live class table. Content reload replaces it.</summary>
    public static class ClassCatalogLive
    {
        public static ClassCatalog Current { get; private set; } = ClassCatalog.CreateDefault();

        public static void Set(ClassCatalog? catalog)
        {
            Current = catalog ?? ClassCatalog.CreateDefault();
            Current.Normalize();
        }
    }
}
