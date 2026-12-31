using System;
using System.Collections.Generic;
using System.Text;

namespace Game.Core
{
    /// <summary>Attribute helpers, save migration, and equip-requirement checks.</summary>
    public static class CharacterStats
    {
        public const string IntelligenceId = "intel";
        public const string LegacyIntelligenceId = "int";
        public static readonly string[] AttrIds = { "str", "dex", "con", IntelligenceId, "wis", "luk" };

        /// <summary>Returns the canonical attribute id. The legacy id "int" is read as "intel".</summary>
        public static string NormalizeId(string? attr)
        {
            var id = (attr ?? "").Trim().ToLowerInvariant();
            return id == LegacyIntelligenceId ? IntelligenceId : id;
        }

        /// <summary>Looks up an attribute value under either id. The canonical id wins if both are present.</summary>
        public static bool TryGetValue<T>(Dictionary<string, T>? values, string? attr, out T value)
        {
            value = default!;
            if (values == null || attr == null)
            {
                return false;
            }

            var id = NormalizeId(attr);
            var found = false;
            foreach (var pair in values)
            {
                if (NormalizeId(pair.Key) != id)
                {
                    continue;
                }

                if (string.Equals(pair.Key, id, StringComparison.OrdinalIgnoreCase))
                {
                    value = pair.Value;
                    return true;
                }

                if (!found)
                {
                    value = pair.Value;
                    found = true;
                }
            }

            return found;
        }

        public static Dictionary<string, T> NormalizeValues<T>(Dictionary<string, T> values)
        {
            var result = new Dictionary<string, T>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in values)
            {
                var id = NormalizeId(pair.Key);
                if (!result.ContainsKey(id) || string.Equals(pair.Key, id, StringComparison.OrdinalIgnoreCase))
                {
                    result[id] = pair.Value;
                }
            }

            return result;
        }

        public static Dictionary<string, int> Snapshot(Character c)
        {
            var snapshot = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var id in AttrIds)
            {
                snapshot[id] = Get(c, id);
            }

            return snapshot;
        }

        public static void ApplyStart(Character c)
        {
            if (c == null)
            {
                return;
            }

            var catalog = ClassCatalogLive.Current;
            if (string.IsNullOrWhiteSpace(c.ClassId) || catalog.FindClass(c.ClassId) == null)
            {
                c.ClassId = catalog.DefaultClass;
            }

            var cls = catalog.FindClass(c.ClassId) ?? catalog.Default();
            c.Str = catalog.StartValue(cls, "str");
            c.Dex = catalog.StartValue(cls, "dex");
            c.Con = catalog.StartValue(cls, "con");
            c.Intel = catalog.StartValue(cls, "intel");
            c.Wis = catalog.StartValue(cls, "wis");
            c.Luk = catalog.StartValue(cls, "luk");
            CaptureStart(c);
            c.GrowthHistory = new List<LevelGainRecord>();
            c.StatsReady = true;
        }

        public static void CaptureStart(Character c)
        {
            c.StartStr = c.Str;
            c.StartDex = c.Dex;
            c.StartCon = c.Con;
            c.StartIntel = c.Intel;
            c.StartWis = c.Wis;
            c.StartLuk = c.Luk;
            c.StartReady = true;
        }

        public static void Ensure(Character c)
        {
            if (c == null)
            {
                return;
            }

            var catalog = ClassCatalogLive.Current;
            if (string.IsNullOrWhiteSpace(c.ClassId) || catalog.FindClass(c.ClassId) == null)
            {
                c.ClassId = catalog.DefaultClass;
                c.ClassJoined = false;
            }

            if (!c.StatsReady || (c.Str <= 0 && c.Dex <= 0 && c.Con <= 0 && c.Intel <= 0 && c.Wis <= 0 && c.Luk <= 0))
            {
                var cls = catalog.FindClass(c.ClassId) ?? catalog.Default();
                if (c.Str <= 0) c.Str = catalog.StartValue(cls, "str");
                if (c.Dex <= 0) c.Dex = catalog.StartValue(cls, "dex");
                if (c.Con <= 0) c.Con = catalog.StartValue(cls, "con");
                if (c.Intel <= 0) c.Intel = catalog.StartValue(cls, "intel");
                if (c.Wis <= 0) c.Wis = catalog.StartValue(cls, "wis");
                if (c.Luk <= 0) c.Luk = catalog.StartValue(cls, "luk");
                c.StatsReady = true;
            }

            if (c.GrowthHistory == null)
            {
                c.GrowthHistory = new List<LevelGainRecord>();
            }

            if (!c.StartReady)
            {
                var startClass = catalog.FindClass(c.ClassId) ?? catalog.Default();
                c.StartStr = catalog.StartValue(startClass, "str");
                c.StartDex = catalog.StartValue(startClass, "dex");
                c.StartCon = catalog.StartValue(startClass, "con");
                c.StartIntel = catalog.StartValue(startClass, "intel");
                c.StartWis = catalog.StartValue(startClass, "wis");
                c.StartLuk = catalog.StartValue(startClass, "luk");
                c.StartReady = true;
            }

            EnsureHistory(c);

            var cap = Math.Max(1, catalog.LevelCap);
            if (c.Level > cap)
            {
                c.Level = cap;
            }
        }

        public static int Get(Character c, string attr)
        {
            switch (NormalizeId(attr))
            {
                case "str": return c.Str;
                case "dex": return c.Dex;
                case "con": return c.Con;
                case "intel": return c.Intel;
                case "wis": return c.Wis;
                case "luk": return c.Luk;
                default: return 0;
            }
        }

        public static void Add(Character c, string attr, int gain)
        {
            if (gain == 0)
            {
                return;
            }

            switch (NormalizeId(attr))
            {
                case "str": c.Str += gain; break;
                case "dex": c.Dex += gain; break;
                case "con": c.Con += gain; break;
                case "intel": c.Intel += gain; break;
                case "wis": c.Wis += gain; break;
                case "luk": c.Luk += gain; break;
            }
        }

        public static void EnsureHistory(Character c)
        {
            if (c.GrowthHistory == null)
            {
                c.GrowthHistory = new List<LevelGainRecord>();
            }

            var need = Math.Max(0, c.Level - 1);
            while (c.GrowthHistory.Count < need)
            {
                c.GrowthHistory.Add(new LevelGainRecord
                {
                    Level = c.GrowthHistory.Count + 2,
                    ClassId = string.IsNullOrWhiteSpace(c.ClassId) ? "passerby" : c.ClassId
                });
            }

            while (c.GrowthHistory.Count > need)
            {
                c.GrowthHistory.RemoveAt(c.GrowthHistory.Count - 1);
            }
        }

        public static void RecordLevelClass(Character c, string classId)
        {
            if (c.GrowthHistory == null)
            {
                c.GrowthHistory = new List<LevelGainRecord>();
            }

            c.GrowthHistory.Add(new LevelGainRecord
            {
                Level = c.Level,
                ClassId = string.IsNullOrWhiteSpace(classId) ? c.ClassId : classId
            });
        }

        /// <summary>
        /// Reverse one gained level: roll the same growth chances as the class that earned it,
        /// subtract those successes, and never drop below starting attributes.
        /// </summary>
        public static void ReverseLevel(Character c, Random rng)
        {
            var catalog = ClassCatalogLive.Current;
            var classId = c.ClassId;
            if (c.GrowthHistory != null && c.GrowthHistory.Count > 0)
            {
                classId = c.GrowthHistory[c.GrowthHistory.Count - 1].ClassId;
                c.GrowthHistory.RemoveAt(c.GrowthHistory.Count - 1);
            }

            var cls = catalog.FindClass(classId) ?? catalog.Default();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var attr in catalog.Attributes)
            {
                var id = NormalizeId(attr.Id);
                if (!seen.Add(id))
                {
                    continue;
                }

                var loss = catalog.RollGain(rng, cls, id);
                var next = Math.Max(StartOf(c, id), Get(c, id) - loss);
                Set(c, id, next);
            }

            c.MaxHp = Math.Max(36, c.MaxHp - Math.Max(1, cls.HpPerLevel));
            c.MaxMana = Math.Max(20, c.MaxMana - Math.Max(0, cls.ManaPerLevel));
            c.BaseAtk = Math.Max(8, c.BaseAtk - Math.Max(0, cls.AtkPerLevel));
            c.BaseDef = Math.Max(3, c.BaseDef - Math.Max(0, cls.DefPerLevel));
        }

        public static void Set(Character c, string attr, int value)
        {
            switch (NormalizeId(attr))
            {
                case "str": c.Str = value; break;
                case "dex": c.Dex = value; break;
                case "con": c.Con = value; break;
                case "intel": c.Intel = value; break;
                case "wis": c.Wis = value; break;
                case "luk": c.Luk = value; break;
            }
        }

        public static int MaxPossible(Character c, string attr)
        {
            var start = StartOf(c, attr);
            var max = start;
            if (c.GrowthHistory == null)
            {
                return max;
            }

            var catalog = ClassCatalogLive.Current;
            for (var i = 0; i < c.GrowthHistory.Count; i++)
            {
                var cls = catalog.FindClass(c.GrowthHistory[i].ClassId) ?? catalog.Default();
                max += Math.Max(1, cls.MaxGainPerLevel);
            }

            return max;
        }

        public static int StartOf(Character c, string attr)
        {
            switch (NormalizeId(attr))
            {
                case "str": return c.StartStr;
                case "dex": return c.StartDex;
                case "con": return c.StartCon;
                case "intel": return c.StartIntel;
                case "wis": return c.StartWis;
                case "luk": return c.StartLuk;
                default: return 0;
            }
        }

        public static string FormatScore(Character c, string lang)
        {
            var catalog = ClassCatalogLive.Current;
            var cls = catalog.FindClass(c.ClassId) ?? catalog.Default();
            var className = Loc.IsChinese(lang) ? cls.Zh : cls.En;
            var sb = new StringBuilder();
            sb.Append(Loc.F(lang, "status.class", className, cls.Id));
            sb.AppendLine();
            var parts = new List<string>();
            foreach (var attr in catalog.Attributes)
            {
                var label = Loc.IsChinese(lang) ? attr.Zh : attr.En;
                parts.Add(label + " " + Get(c, attr.Id));
            }

            sb.AppendLine(string.Join("  ", parts));
            sb.Append(Loc.F(lang, "status.deaths", c.Deaths));
            return sb.ToString();
        }

        public static void AssignRequirements(Item item)
        {
            if (item == null)
            {
                return;
            }

            if (string.Equals(item.Source, "local", StringComparison.OrdinalIgnoreCase) && !item.EffectsRolled)
            {
                item.RequirementsSet = false;
                item.ReqLevel = 0;
                item.ReqStr = item.ReqDex = item.ReqCon = item.ReqInt = item.ReqWis = item.ReqLuk = 0;
                return;
            }

            var rules = ClassCatalogLive.Current.Requirements ?? new RequirementRules();
            var rank = EffectCatalog.Quality.RankOf(item.QualityId);
            if (!string.IsNullOrWhiteSpace(item.GemId))
            {
                item.RequirementsSet = true;
                item.ReqLevel = Math.Max(1, rules.GemMinLevel);
                return;
            }

            if (!string.IsNullOrWhiteSpace(item.ScrollKind))
            {
                item.RequirementsSet = true;
                item.ReqLevel = Math.Max(1, rules.ScrollMinLevel + Math.Max(0, rank - 1));
                return;
            }

            if (item.Kind != ItemKind.Weapon && item.Kind != ItemKind.Armor)
            {
                item.RequirementsSet = false;
                return;
            }

            var storedLevel = item.ReqLevel;
            var storedStr = item.ReqStr;
            var storedDex = item.ReqDex;
            var storedCon = item.ReqCon;
            var storedInt = item.ReqInt;
            var storedWis = item.ReqWis;
            var storedLuk = item.ReqLuk;
            var keep = item.RequirementsSet &&
                       ((!rules.UpgradeChangesRequirements && item.UpgradeLevel > 0) ||
                        (!rules.AnomalyChangesRequirements && item.Anomaly));

            item.RequirementsSet = true;
            if (keep)
            {
                item.ReqLevel = storedLevel;
                item.ReqStr = storedStr;
                item.ReqDex = storedDex;
                item.ReqCon = storedCon;
                item.ReqInt = storedInt;
                item.ReqWis = storedWis;
                item.ReqLuk = storedLuk;
                return;
            }

            var baseStat = item.Kind == ItemKind.Weapon ? Math.Max(0, item.BaseAtkBonus) : Math.Max(0, item.BaseDefBonus);
            var levelBase = item.Kind == ItemKind.Weapon ? rules.WeaponLevelBase : rules.ArmorLevelBase;
            item.ReqLevel = Math.Max(1, levelBase + rank * Math.Max(0, rules.LevelPerQuality));
            var attr = Math.Max(0, rules.AttrBase + rank * Math.Max(0, rules.AttrPerQuality) + Math.Max(0, baseStat - 1) * Math.Max(0, rules.AttrPerBaseStat));
            item.ReqStr = item.ReqDex = item.ReqCon = item.ReqInt = item.ReqWis = item.ReqLuk = 0;
            if (item.Kind == ItemKind.Weapon)
            {
                item.ReqStr = attr;
            }
            else
            {
                item.ReqCon = attr;
            }
        }

        public static List<string> Unmet(Character c, Item item, string lang)
        {
            var unmet = new List<string>();
            if (c == null || item == null || !item.RequirementsSet)
            {
                return unmet;
            }

            if (item.ReqLevel > 0 && c.Level < item.ReqLevel)
            {
                unmet.Add(Loc.F(lang, "req.level", item.ReqLevel, c.Level));
            }

            AddUnmet(unmet, lang, "str", item.ReqStr, c.Str);
            AddUnmet(unmet, lang, "dex", item.ReqDex, c.Dex);
            AddUnmet(unmet, lang, "con", item.ReqCon, c.Con);
            AddUnmet(unmet, lang, "intel", item.ReqInt, c.Intel);
            AddUnmet(unmet, lang, "wis", item.ReqWis, c.Wis);
            AddUnmet(unmet, lang, "luk", item.ReqLuk, c.Luk);
            return unmet;
        }

        public static string ClassRestrictionLine(Character? viewer, Item item, string lang)
        {
            var text = ClassCatalogLive.Current.RestrictionText(item, lang);
            if (string.IsNullOrWhiteSpace(text))
            {
                return "";
            }

            var line = Loc.T(lang, "class.restrict") + " " + text;
            if (viewer != null && !ClassCatalogLive.Current.Allows(viewer, item))
            {
                line = ColorMarkup.Wrap("negative", line);
            }

            return line;
        }

        public static string AffinityLine(Character? viewer, Item item, string lang)
        {
            if (item == null || (item.Kind != ItemKind.Weapon && item.Kind != ItemKind.Armor))
            {
                return "";
            }

            var affinity = AffinityCatalogLive.Current.Resolve(viewer, item);
            var label = AffinityCatalogLive.Current.FindLabel(affinity.Label);
            var labelText = label == null ? affinity.Label : (Loc.IsChinese(lang) ? label.Zh : label.En);
            var colour = string.Equals(affinity.Label, "poor", StringComparison.OrdinalIgnoreCase) ? "negative" :
                string.Equals(affinity.Label, "good", StringComparison.OrdinalIgnoreCase) ? "positive" : "system";
            var bits = new List<string>();
            if (item.Kind == ItemKind.Weapon)
            {
                bits.Add(Loc.F(lang, "affinity.atk", AffinityCatalogLive.Current.EffectiveAtk(viewer, item), item.AtkBonus));
            }
            else
            {
                bits.Add(Loc.F(lang, "affinity.def", AffinityCatalogLive.Current.EffectiveDef(viewer, item), item.DefBonus));
            }

            bits.Add(ColorMarkup.Wrap(colour, Loc.F(lang, "affinity.label", labelText)));
            return string.Join("  ", bits);
        }

        public static string RequirementLine(Character? viewer, Item item, string lang)
        {
            if (item == null || !item.RequirementsSet)
            {
                return "";
            }

            var bits = new List<string>();
            if (item.ReqLevel > 0)
            {
                var text = Loc.F(lang, "req.levelShort", item.ReqLevel);
                if (viewer != null && viewer.Level < item.ReqLevel)
                {
                    text = ColorMarkup.Wrap("negative", text);
                }

                bits.Add(text);
            }

            AddReqBit(bits, viewer, lang, "str", item.ReqStr, viewer != null ? viewer.Str : 0);
            AddReqBit(bits, viewer, lang, "dex", item.ReqDex, viewer != null ? viewer.Dex : 0);
            AddReqBit(bits, viewer, lang, "con", item.ReqCon, viewer != null ? viewer.Con : 0);
            AddReqBit(bits, viewer, lang, "intel", item.ReqInt, viewer != null ? viewer.Intel : 0);
            AddReqBit(bits, viewer, lang, "wis", item.ReqWis, viewer != null ? viewer.Wis : 0);
            AddReqBit(bits, viewer, lang, "luk", item.ReqLuk, viewer != null ? viewer.Luk : 0);
            if (bits.Count == 0)
            {
                return "";
            }

            return Loc.T(lang, "req.line") + " " + string.Join(", ", bits);
        }

        private static void AddUnmet(List<string> unmet, string lang, string attr, int need, int have)
        {
            if (need <= 0 || have >= need)
            {
                return;
            }

            var def = ClassCatalogLive.Current.FindAttribute(attr);
            var label = def == null ? attr.ToUpperInvariant() : (Loc.IsChinese(lang) ? def.Zh : def.En);
            unmet.Add(Loc.F(lang, "req.attr", label, need, have));
        }

        private static void AddReqBit(List<string> bits, Character? viewer, string lang, string attr, int need, int have)
        {
            if (need <= 0)
            {
                return;
            }

            var def = ClassCatalogLive.Current.FindAttribute(attr);
            var label = def == null ? attr.ToUpperInvariant() : (Loc.IsChinese(lang) ? def.Zh : def.En);
            var text = label + " " + need;
            if (viewer != null && have < need)
            {
                text = ColorMarkup.Wrap("negative", text);
            }

            bits.Add(text);
        }
    }
}
