using System;
using System.Collections.Generic;

namespace Game.Core
{
    /// <summary>One spawn-time quality grade. Independent of the +N upgrade level.</summary>
    public sealed class QualityGradeDef
    {
        public string Id { get; set; } = "";
        public int Rank { get; set; }
        public string En { get; set; } = "";
        public string Zh { get; set; } = "";
        public int Weight { get; set; } = 10;
        public int StatBonus { get; set; }
        public int SocketBonus { get; set; }
        public int EnchantSlots { get; set; } = 1;
        public int EnchantPower { get; set; } = 1;
    }

    /// <summary>Ten quality grades rolled when equipment is created. Upgrade scrolls never change this.</summary>
    public sealed class QualityCatalog
    {
        public double NoneChance { get; set; } = 0.95;
        public List<QualityGradeDef> Grades { get; set; } = new List<QualityGradeDef>();

        public QualityGradeDef? Find(string id)
        {
            if (Grades == null || string.IsNullOrWhiteSpace(id))
            {
                return null;
            }

            for (var i = 0; i < Grades.Count; i++)
            {
                if (string.Equals(Grades[i].Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    return Grades[i];
                }
            }

            return null;
        }

        public string? Validate()
        {
            if (NoneChance < 0 || NoneChance > 1)
            {
                return "quality noneChance must be between 0 and 1.";
            }

            if (Grades == null)
            {
                Grades = new List<QualityGradeDef>();
            }

            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < Grades.Count; i++)
            {
                var grade = Grades[i];
                if (string.IsNullOrWhiteSpace(grade.Id) || string.IsNullOrWhiteSpace(grade.En) || string.IsNullOrWhiteSpace(grade.Zh))
                {
                    return "Each quality grade needs an id, an English name, and a zh-TW name.";
                }

                if (!ids.Add(grade.Id))
                {
                    return "Duplicate quality id: " + grade.Id;
                }

                if (grade.Weight < 0 || grade.EnchantSlots < 0 || grade.SocketBonus < 0)
                {
                    return "Quality " + grade.Id + " has a negative weight, socket bonus, or enchant slot count.";
                }
            }

            return null;
        }

        public static QualityCatalog CreateDefault()
        {
            var catalog = new QualityCatalog();
            catalog.Grades.Add(Grade("fine", 1, "Fine", "精良", 36, 1, 0, 1, 1));
            catalog.Grades.Add(Grade("superior", 2, "Superior", "優質", 24, 1, 0, 1, 1));
            catalog.Grades.Add(Grade("exquisite", 3, "Exquisite", "精緻", 16, 2, 1, 1, 2));
            catalog.Grades.Add(Grade("masterwork", 4, "Masterwork", "大師", 10, 2, 1, 2, 2));
            catalog.Grades.Add(Grade("heroic", 5, "Heroic", "英雄", 6, 3, 1, 2, 3));
            catalog.Grades.Add(Grade("epic", 6, "Epic", "史詩", 4, 3, 1, 2, 3));
            catalog.Grades.Add(Grade("mythic", 7, "Mythic", "神話", 2, 4, 2, 2, 4));
            catalog.Grades.Add(Grade("legendary", 8, "Legendary", "傳說", 1, 4, 2, 3, 4));
            catalog.Grades.Add(Grade("divine", 9, "Divine", "神聖", 1, 5, 2, 3, 5));
            catalog.Grades.Add(Grade("godforged", 10, "Godforged", "神鑄", 1, 6, 2, 3, 5));
            return catalog;
        }

        public int RankOf(string? id)
        {
            var grade = Find(id ?? "");
            return grade == null ? 0 : grade.Rank;
        }

        public int EnchantPowerOf(string? id)
        {
            var grade = Find(id ?? "");
            if (grade == null)
            {
                return 1;
            }

            return Math.Max(1, grade.EnchantPower);
        }

        private static QualityGradeDef Grade(string id, int rank, string en, string zh, int weight, int stat, int sockets, int slots, int power)
        {
            return new QualityGradeDef
            {
                Id = id,
                Rank = rank,
                En = en,
                Zh = zh,
                Weight = weight,
                StatBonus = stat,
                SocketBonus = sockets,
                EnchantSlots = slots,
                EnchantPower = power
            };
        }
    }
}
