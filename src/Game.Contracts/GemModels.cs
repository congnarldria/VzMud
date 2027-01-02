using System;
using System.Collections.Generic;

namespace Game.Core
{
    public sealed class GemDef
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Zh { get; set; } = "";
        public int WeaponFire { get; set; }
        public int WeaponFrostMs { get; set; }
        public int WeaponAtk { get; set; }
        public int ArmorHp { get; set; }
        public int ArmorDef { get; set; }
        public double ArmorResist { get; set; }
    }

    public sealed class GemTierDef
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Zh { get; set; } = "";
        public double Mul { get; set; } = 1;
        public int Weight { get; set; } = 10;
    }

    public sealed class GemCatalog
    {
        public bool UnsocketDestroysGem { get; set; } = true;
        public int UnsocketGoldCost { get; set; } = 25;
        public int WeaponSocketMin { get; set; }
        public int WeaponSocketMax { get; set; } = 3;
        public int ArmorSocketMin { get; set; }
        public int ArmorSocketMax { get; set; } = 2;
        /// <summary>Chance that newly generated equipment receives sockets.</summary>
        public double SocketChance { get; set; } = 0.10;
        public List<GemDef> Gems { get; set; } = new List<GemDef>();
        public List<GemTierDef> Tiers { get; set; } = new List<GemTierDef>();

        public GemDef? FindGem(string id)
        {
            if (Gems == null || string.IsNullOrWhiteSpace(id))
            {
                return null;
            }

            for (var i = 0; i < Gems.Count; i++)
            {
                if (string.Equals(Gems[i].Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    return Gems[i];
                }
            }

            return null;
        }

        public GemTierDef? FindTier(string id)
        {
            if (Tiers == null)
            {
                return null;
            }

            var key = string.IsNullOrWhiteSpace(id) ? "normal" : id;
            for (var i = 0; i < Tiers.Count; i++)
            {
                if (string.Equals(Tiers[i].Id, key, StringComparison.OrdinalIgnoreCase))
                {
                    return Tiers[i];
                }
            }

            return null;
        }

        public string? Validate()
        {
            if (!(SocketChance >= 0 && SocketChance <= 1))
                return "socketChance must be between 0 and 1.";
            if (WeaponSocketMin < 0 || WeaponSocketMax < WeaponSocketMin || ArmorSocketMin < 0 || ArmorSocketMax < ArmorSocketMin)
            {
                return "Socket ranges are invalid.";
            }

            if (Gems == null) Gems = new List<GemDef>();
            if (Tiers == null) Tiers = new List<GemTierDef>();
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < Gems.Count; i++)
            {
                if (string.IsNullOrWhiteSpace(Gems[i].Id) || string.IsNullOrWhiteSpace(Gems[i].Name) || string.IsNullOrWhiteSpace(Gems[i].Zh))
                {
                    return "Each gem needs an id, an English name, and a zh-TW name.";
                }

                if (!ids.Add(Gems[i].Id))
                {
                    return "Duplicate gem id: " + Gems[i].Id;
                }
            }

            return null;
        }

        public static GemCatalog CreateDefault()
        {
            var catalog = new GemCatalog();
            catalog.Gems.Add(new GemDef { Id = "ruby", Name = "Ruby", Zh = "紅寶石", WeaponFire = 2, ArmorHp = 4 });
            catalog.Gems.Add(new GemDef { Id = "sapphire", Name = "Sapphire", Zh = "藍寶石", WeaponFrostMs = 350, ArmorResist = 0.1 });
            catalog.Gems.Add(new GemDef { Id = "emerald", Name = "Emerald", Zh = "綠寶石", WeaponAtk = 1, ArmorDef = 1 });
            catalog.Gems.Add(new GemDef { Id = "topaz", Name = "Topaz", Zh = "黃寶石", WeaponAtk = 1, ArmorHp = 2 });
            catalog.Gems.Add(new GemDef { Id = "diamond", Name = "Diamond", Zh = "鑽石", WeaponAtk = 2, ArmorDef = 2 });
            catalog.Tiers.Add(new GemTierDef { Id = "chipped", Name = "Chipped", Zh = "裂紋", Mul = 0.5, Weight = 40 });
            catalog.Tiers.Add(new GemTierDef { Id = "flawed", Name = "Flawed", Zh = "有瑕", Mul = 0.75, Weight = 30 });
            catalog.Tiers.Add(new GemTierDef { Id = "normal", Name = "Normal", Zh = "普通", Mul = 1, Weight = 20 });
            catalog.Tiers.Add(new GemTierDef { Id = "flawless", Name = "Flawless", Zh = "完美", Mul = 1.5, Weight = 10 });
            return catalog;
        }
    }
}
