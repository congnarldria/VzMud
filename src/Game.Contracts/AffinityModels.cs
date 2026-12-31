using System;
using System.Collections.Generic;

namespace Game.Core
{
    /// <summary>One affinity label such as Good or Poor.</summary>
    public sealed class AffinityLabelDef
    {
        public string Id { get; set; } = "";
        public string En { get; set; } = "";
        public string Zh { get; set; } = "";
        public double MinMul { get; set; }
    }

    /// <summary>How one class or class family uses one gear type.</summary>
    public sealed class AffinityRow
    {
        public string GearType { get; set; } = "";
        public string Family { get; set; } = "";
        public string ClassId { get; set; } = "";
        public double AtkMul { get; set; } = 1;
        public double DefMul { get; set; } = 1;
        public double SpellMul { get; set; } = 1;
        public double CritBonus { get; set; }
        public double SpellPenalty { get; set; }
        public string Label { get; set; } = "fair";
    }

    /// <summary>Resolved affinity for one wearer and one item.</summary>
    public sealed class AffinityResult
    {
        public double AtkMul { get; set; } = 1;
        public double DefMul { get; set; } = 1;
        public double SpellMul { get; set; } = 1;
        public double CritBonus { get; set; }
        public double SpellPenalty { get; set; }
        public string Label { get; set; } = "fair";
        public string GearType { get; set; } = "";
    }

    /// <summary>
    /// Class affinity by gear type. Loaded from content/affinities.json.
    /// Exact class rows override family rows. Passerby uses a flat multiplier.
    /// </summary>
    public sealed class AffinityCatalog
    {
        public double PasserbyMul { get; set; } = 0.95;
        public List<AffinityLabelDef> Labels { get; set; } = new List<AffinityLabelDef>();
        public List<AffinityRow> Rows { get; set; } = new List<AffinityRow>();

        public string? Validate()
        {
            if (PasserbyMul < 0)
            {
                return "affinities passerbyMul cannot be negative.";
            }

            if (Labels == null) Labels = new List<AffinityLabelDef>();
            if (Rows == null) Rows = new List<AffinityRow>();

            var labelIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < Labels.Count; i++)
            {
                var label = Labels[i];
                if (string.IsNullOrWhiteSpace(label.Id) || string.IsNullOrWhiteSpace(label.En) || string.IsNullOrWhiteSpace(label.Zh))
                {
                    return "Each affinity label needs an id, an English name, and a zh-TW name.";
                }

                if (!labelIds.Add(label.Id))
                {
                    return "Duplicate affinity label: " + label.Id;
                }
            }

            for (var i = 0; i < Rows.Count; i++)
            {
                var row = Rows[i];
                if (string.IsNullOrWhiteSpace(row.GearType))
                {
                    return "Each affinity row needs a gearType.";
                }

                if (string.IsNullOrWhiteSpace(row.Family) && string.IsNullOrWhiteSpace(row.ClassId))
                {
                    return "Affinity row " + row.GearType + " needs a family or classId.";
                }

                if (row.AtkMul < 0 || row.DefMul < 0 || row.SpellMul < 0 || row.SpellPenalty < 0)
                {
                    return "Affinity row " + row.GearType + " has a negative multiplier.";
                }
            }

            return null;
        }

        public AffinityLabelDef? FindLabel(string id)
        {
            if (Labels == null || string.IsNullOrWhiteSpace(id))
            {
                return null;
            }

            for (var i = 0; i < Labels.Count; i++)
            {
                if (string.Equals(Labels[i].Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    return Labels[i];
                }
            }

            return null;
        }

        public AffinityResult Resolve(Character? wearer, Item? item)
        {
            var result = new AffinityResult();
            if (item == null)
            {
                return result;
            }

            result.GearType = GearTypeOf(item);
            var catalog = ClassCatalogLive.Current;
            var classId = wearer != null ? wearer.ClassId : catalog.DefaultClass;
            var cls = catalog.FindClass(classId) ?? catalog.Default();
            if (string.Equals(cls.Id, catalog.DefaultClass, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(cls.Path, "passerby", StringComparison.OrdinalIgnoreCase))
            {
                result.AtkMul = PasserbyMul;
                result.DefMul = PasserbyMul;
                result.SpellMul = PasserbyMul;
                result.Label = LabelFor(PasserbyMul);
                return result;
            }

            var row = FindRow(result.GearType, cls.Id, RootOf(cls));
            if (row == null)
            {
                result.Label = LabelFor(1);
                return result;
            }

            result.AtkMul = row.AtkMul;
            result.DefMul = row.DefMul;
            result.SpellMul = row.SpellMul * Math.Max(0, 1 - row.SpellPenalty);
            result.CritBonus = row.CritBonus;
            result.SpellPenalty = row.SpellPenalty;
            result.Label = string.IsNullOrWhiteSpace(row.Label) ? LabelFor(Math.Max(row.AtkMul, row.DefMul)) : row.Label;
            return result;
        }

        public int EffectiveAtk(Character? wearer, Item? item)
        {
            if (item == null)
            {
                return 0;
            }

            return Math.Max(0, (int)Math.Round(item.AtkBonus * Resolve(wearer, item).AtkMul));
        }

        public int EffectiveDef(Character? wearer, Item? item)
        {
            if (item == null)
            {
                return 0;
            }

            return Math.Max(0, (int)Math.Round(item.DefBonus * Resolve(wearer, item).DefMul));
        }

        public static string GearTypeOf(Item item)
        {
            if (item == null)
            {
                return "";
            }

            if (!string.IsNullOrWhiteSpace(item.GearType))
            {
                return item.GearType.Trim().ToLowerInvariant();
            }

            var id = (item.ShortId ?? "").ToLowerInvariant();
            if (id.Contains("dagger") || id.Contains("kris")) return "dagger";
            if (id.Contains("axe")) return "axe";
            if (id.Contains("bow")) return "bow";
            if (id.Contains("staff")) return "staff";
            if (id.Contains("wand")) return "wand";
            if (id.Contains("mace")) return "mace";
            if (id.Contains("shield")) return "shield";
            if (id.Contains("sword") || id.Contains("blade")) return "sword";
            if (id.Contains("plate") || id.Contains("mail")) return "heavy";
            if (id.Contains("robe") || id.Contains("charm")) return "cloth";
            if (id.Contains("leather") || id.Contains("cap")) return "light";
            if (item.Kind == ItemKind.Weapon) return "sword";
            if (item.Kind == ItemKind.Armor) return "light";
            return "";
        }

        public static AffinityCatalog CreateDefault()
        {
            var catalog = new AffinityCatalog();
            catalog.Labels.Add(Label("good", "Good", "良好", 1.1));
            catalog.Labels.Add(Label("fair", "Fair", "普通", 0.9));
            catalog.Labels.Add(Label("poor", "Poor", "不佳", 0));

            AddFamily(catalog, "sword", "warrior", 1.15, 1, 1, 0, 0, "good");
            AddFamily(catalog, "axe", "warrior", 1.25, 1, 0.9, 0, 0, "good");
            AddFamily(catalog, "mace", "warrior", 1.15, 1, 1, 0, 0, "good");
            AddFamily(catalog, "dagger", "warrior", 0.85, 1, 0.9, 0, 0, "poor");
            AddFamily(catalog, "bow", "warrior", 0.8, 1, 0.85, 0, 0, "poor");
            AddFamily(catalog, "staff", "warrior", 0.7, 1, 0.7, 0, 0.2, "poor");
            AddFamily(catalog, "wand", "warrior", 0.7, 1, 0.7, 0, 0.2, "poor");
            AddFamily(catalog, "heavy", "warrior", 1, 1.0, 1, 0, 0, "good");
            AddFamily(catalog, "light", "warrior", 1, 0.9, 1, 0, 0, "fair");
            AddFamily(catalog, "cloth", "warrior", 1, 0.7, 0.85, 0, 0.1, "poor");
            AddFamily(catalog, "shield", "warrior", 1, 1.15, 1, 0, 0, "good");

            AddFamily(catalog, "staff", "mage", 1.1, 1, 1.3, 0, 0, "good");
            AddFamily(catalog, "wand", "mage", 1.05, 1, 1.25, 0, 0, "good");
            AddFamily(catalog, "dagger", "mage", 0.9, 1, 1.0, 0, 0, "fair");
            AddFamily(catalog, "sword", "mage", 0.75, 1, 0.85, 0, 0.1, "poor");
            AddFamily(catalog, "axe", "mage", 0.65, 1, 0.7, 0, 0.2, "poor");
            AddFamily(catalog, "mace", "mage", 0.8, 1, 0.9, 0, 0, "poor");
            AddFamily(catalog, "bow", "mage", 0.75, 1, 0.85, 0, 0, "poor");
            AddFamily(catalog, "cloth", "mage", 1, 1.15, 1.15, 0, 0, "good");
            AddFamily(catalog, "light", "mage", 1, 0.85, 0.95, 0, 0, "fair");
            AddFamily(catalog, "heavy", "mage", 1, 0.6, 0.7, 0, 0.25, "poor");
            AddFamily(catalog, "shield", "mage", 1, 0.7, 0.8, 0, 0.15, "poor");

            AddFamily(catalog, "dagger", "rogue", 1.25, 1, 1.0, 8, 0, "good");
            AddFamily(catalog, "bow", "rogue", 1.15, 1, 0.95, 4, 0, "good");
            AddFamily(catalog, "sword", "rogue", 1.0, 1, 0.9, 2, 0, "fair");
            AddFamily(catalog, "axe", "rogue", 0.8, 1, 0.8, 0, 0, "poor");
            AddFamily(catalog, "staff", "rogue", 0.75, 1, 0.85, 0, 0, "poor");
            AddFamily(catalog, "wand", "rogue", 0.8, 1, 0.9, 0, 0, "poor");
            AddFamily(catalog, "mace", "rogue", 0.85, 1, 0.85, 0, 0, "poor");
            AddFamily(catalog, "light", "rogue", 1, 1.15, 1, 2, 0, "good");
            AddFamily(catalog, "cloth", "rogue", 1, 1.0, 1, 0, 0, "fair");
            AddFamily(catalog, "heavy", "rogue", 1, 0.7, 0.85, 0, 0.1, "poor");
            AddFamily(catalog, "shield", "rogue", 1, 0.75, 0.9, 0, 0, "poor");

            AddFamily(catalog, "mace", "cleric", 1.25, 1, 1.15, 0, 0, "good");
            AddFamily(catalog, "staff", "cleric", 1.1, 1, 1.15, 0, 0, "good");
            AddFamily(catalog, "sword", "cleric", 0.95, 1, 1.0, 0, 0, "fair");
            AddFamily(catalog, "wand", "cleric", 1.0, 1, 1.1, 0, 0, "fair");
            AddFamily(catalog, "dagger", "cleric", 0.8, 1, 0.9, 0, 0, "poor");
            AddFamily(catalog, "axe", "cleric", 0.85, 1, 0.9, 0, 0, "poor");
            AddFamily(catalog, "bow", "cleric", 0.8, 1, 0.9, 0, 0, "poor");
            AddFamily(catalog, "heavy", "cleric", 1, 1.05, 1.05, 0, 0, "good");
            AddFamily(catalog, "cloth", "cleric", 1, 1.1, 1.1, 0, 0, "good");
            AddFamily(catalog, "light", "cleric", 1, 1.0, 1.0, 0, 0, "fair");
            AddFamily(catalog, "shield", "cleric", 1, 1.1, 1.05, 0, 0, "good");

            AddClass(catalog, "axe", "berserker", 1.4, 1, 0.85, 4, 0, "good");
            AddClass(catalog, "heavy", "bulwark", 1, 1.25, 0.9, 0, 0, "good");
            AddClass(catalog, "staff", "arcanist", 1.15, 1, 1.45, 0, 0, "good");
            AddClass(catalog, "cloth", "sage", 1, 1.2, 1.25, 0, 0, "good");
            AddClass(catalog, "dagger", "assassin", 1.4, 1, 1.0, 12, 0, "good");
            AddClass(catalog, "bow", "pathfinder", 1.3, 1, 0.95, 6, 0, "good");
            AddClass(catalog, "mace", "templar", 1.35, 1, 1.15, 0, 0, "good");
            AddClass(catalog, "shield", "templar", 1, 1.25, 1.05, 0, 0, "good");
            AddClass(catalog, "staff", "oracle", 1.15, 1, 1.3, 0, 0, "good");
            return catalog;
        }

        private AffinityRow? FindRow(string gearType, string classId, string family)
        {
            AffinityRow? familyRow = null;
            if (Rows == null)
            {
                return null;
            }

            for (var i = 0; i < Rows.Count; i++)
            {
                var row = Rows[i];
                if (!string.Equals(row.GearType, gearType, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(row.ClassId) &&
                    string.Equals(row.ClassId, classId, StringComparison.OrdinalIgnoreCase))
                {
                    return row;
                }

                if (familyRow == null &&
                    string.IsNullOrWhiteSpace(row.ClassId) &&
                    string.Equals(row.Family, family, StringComparison.OrdinalIgnoreCase))
                {
                    familyRow = row;
                }
            }

            return familyRow;
        }

        private string LabelFor(double mul)
        {
            if (Labels != null)
            {
                AffinityLabelDef? best = null;
                for (var i = 0; i < Labels.Count; i++)
                {
                    if (mul + 0.0001 >= Labels[i].MinMul && (best == null || Labels[i].MinMul >= best.MinMul))
                    {
                        best = Labels[i];
                    }
                }

                if (best != null)
                {
                    return best.Id;
                }
            }

            if (mul >= 1.1) return "good";
            if (mul >= 0.9) return "fair";
            return "poor";
        }

        private static string RootOf(ClassDef cls)
        {
            return string.IsNullOrWhiteSpace(cls.RootId) ? cls.Id : cls.RootId;
        }

        private static AffinityLabelDef Label(string id, string en, string zh, double min)
        {
            return new AffinityLabelDef { Id = id, En = en, Zh = zh, MinMul = min };
        }

        private static void AddFamily(AffinityCatalog catalog, string gear, string family, double atk, double def, double spell, double crit, double penalty, string label)
        {
            catalog.Rows.Add(new AffinityRow
            {
                GearType = gear, Family = family, AtkMul = atk, DefMul = def, SpellMul = spell,
                CritBonus = crit, SpellPenalty = penalty, Label = label
            });
        }

        private static void AddClass(AffinityCatalog catalog, string gear, string classId, double atk, double def, double spell, double crit, double penalty, string label)
        {
            catalog.Rows.Add(new AffinityRow
            {
                GearType = gear, ClassId = classId, AtkMul = atk, DefMul = def, SpellMul = spell,
                CritBonus = crit, SpellPenalty = penalty, Label = label
            });
        }
    }

    /// <summary>Live affinity table. Content reload replaces it.</summary>
    public static class AffinityCatalogLive
    {
        public static AffinityCatalog Current { get; private set; } = AffinityCatalog.CreateDefault();

        public static void Set(AffinityCatalog? catalog)
        {
            Current = catalog ?? AffinityCatalog.CreateDefault();
        }
    }
}
