using System;
using System.Collections.Generic;

namespace Game.Core
{
    /// <summary>One edible fruit or vegetable with a unique timed buff.</summary>
    public sealed class FoodDef
    {
        public string Id { get; set; } = "";
        public string En { get; set; } = "";
        public string Zh { get; set; } = "";
        public string EffectType { get; set; } = "";
        public double Magnitude { get; set; }
        public int DurationMs { get; set; } = 120000;
        public string DescriptionEn { get; set; } = "";
        public string DescriptionZh { get; set; } = "";
        public int ShopPrice { get; set; }
    }

    /// <summary>Catalog of fruits and vegetables loaded from content/foods.json.</summary>
    public sealed class FoodCatalog
    {
        // Legacy settings retained for content compatibility. Food buffs only come from actually eating food.
        public double MonsterFoodChance { get; set; } = 0;
        public int MonsterMaxFoods { get; set; } = 0;
        public List<FoodDef> Foods { get; set; } = new List<FoodDef>();
        public FeedingConfig? Feeding { get; set; }

        public FoodDef? Find(string id)
        {
            if (Foods == null || string.IsNullOrWhiteSpace(id)) return null;
            var key = id.StartsWith("food:", StringComparison.OrdinalIgnoreCase) ? id.Substring(5) : id;
            for (var i = 0; i < Foods.Count; i++)
            {
                if (string.Equals(Foods[i].Id, key, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(Foods[i].En, key, StringComparison.OrdinalIgnoreCase))
                {
                    return Foods[i];
                }
            }
            return null;
        }

        public string? Validate()
        {
            if (Foods == null) Foods = new List<FoodDef>();
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var effects = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in Foods)
            {
                if (string.IsNullOrWhiteSpace(f.Id) || string.IsNullOrWhiteSpace(f.En) || string.IsNullOrWhiteSpace(f.Zh))
                    return "Each food needs id, en, and zh.";
                if (!ids.Add(f.Id))
                    return "Duplicate food id: " + f.Id;
                if (string.IsNullOrWhiteSpace(f.EffectType))
                    return "Food " + f.Id + " needs an effectType.";
                if (!effects.Add(f.EffectType))
                    return "Duplicate food effectType: " + f.EffectType;
                if (f.DurationMs <= 0)
                    return "Food " + f.Id + " needs positive durationMs.";
            }
            return Feeding?.Validate(Foods);
        }

        public static FoodCatalog CreateDefault()
        {
            var c = new FoodCatalog();
            c.Foods.AddRange(new[]
            {
                Make("pineapple",    "Pineapple",     "鳳梨",   "attackSpeed",  0.05, 120000, "Slightly raises attack speed (+5%).",      "略微提升攻擊速度（+5%）。", 15),
                Make("guava",        "Guava",         "芭樂",   "maxHp",        6,    120000, "Slightly raises max HP (+6).",             "略微提升最大生命值（+6）。", 12),
                Make("mango",        "Mango",         "芒果",   "critChance",   0.03, 120000, "Slightly raises critical chance (+3%).",   "略微提升暴擊率（+3%）。", 18),
                Make("lychee",       "Lychee",        "荔枝",   "manaRegen",    1,    120000, "Restores 1 MP per heartbeat.",             "每次心跳回復 1 點魔力。", 16),
                Make("papaya",       "Papaya",        "木瓜",   "healBonus",    0.10, 120000, "Boosts healing received (+10%).",          "提升受到的治療效果（+10%）。", 14),
                Make("banana",       "Banana",        "香蕉",   "speed",        1,    120000, "Slightly raises movement speed (+1 SPD).", "略微提升敏捷速度（+1 SPD）。", 10),
                Make("water-spinach","Water Spinach", "空心菜", "hpRegen",      1,    120000, "Restores 1 HP per heartbeat.",             "每次心跳回復 1 點生命值。", 12),
                Make("cabbage",      "Cabbage",       "高麗菜", "def",          1,    120000, "Slightly raises defense (+1 DEF).",        "略微提升防禦力（+1 DEF）。", 10),
                Make("bitter-melon", "Bitter Melon",  "苦瓜",   "poisonResist", 0.15, 120000, "Reduces status damage (+15% resist).",     "提升負面狀態抗性（+15%）。", 14),
                Make("sweet-potato", "Sweet Potato",  "地瓜",   "atk",          1,    120000, "Slightly raises attack (+1 ATK).",         "略微提升攻擊力（+1 ATK）。", 12),
                Make("bok-choy",     "Bok Choy",      "青江菜", "dodge",        0.03, 120000, "Slightly raises dodge chance (+3%).",      "略微提升閃避率（+3%）。", 14),
                Make("eggplant",     "Eggplant",      "茄子",   "maxMana",      5,    120000, "Slightly raises max MP (+5).",             "略微提升最大魔力（+5）。", 14),
                Make("dragon-fruit", "Dragon Fruit",  "火龍果", "expBonus",     0.05, 120000, "Grants +5% bonus experience.",             "獲得額外 5% 經驗值。", 20),
                Make("taro",         "Taro",          "芋頭",   "shield",       4,    120000, "Grants a light 4-point damage cushion.",   "賦予 4 點輕量傷害緩衝。", 15),
                Make("pomelo",       "Pomelo",        "柚子",   "goldBonus",    0.08, 120000, "Grants +8% bonus gold drops.",             "金幣掉落增加 8%。", 18),
                Make("bamboo-shoot", "Bamboo Shoot",  "竹筍",   "lifesteal",    0.03, 120000, "Drains 3% of damage dealt as HP.",         "吸取造成傷害的 3% 轉為生命。", 20),
            });
            return c;
        }

        private static FoodDef Make(string id, string en, string zh, string eff, double mag, int dur, string descEn, string descZh, int price)
        {
            return new FoodDef
            {
                Id = id, En = en, Zh = zh, EffectType = eff, Magnitude = mag, DurationMs = dur,
                DescriptionEn = descEn, DescriptionZh = descZh, ShopPrice = price
            };
        }
    }
}
