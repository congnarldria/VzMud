using System;

namespace Game.Core
{
    /// <summary>
    /// 本地詞綴庫：前綴 + 屬性 + 武器類型 + 後綴。
    /// 數值依地城深度設上限，確保掛機裝與未來 AI 命名裝都能公平 PK。
    /// </summary>
    public static class LootGenerator
    {
        private static readonly string[] Prefixes =
        {
            "生鏽的", "鋒利的", "古老的", "詛咒的", "祝福的", "沉重的", "輕盈的", "破損的", "華麗的", "無名的"
        };

        private static readonly string[] Attributes =
        {
            "劇毒", "火焰", "寒冰", "雷電", "神聖", "暗影", "吸血", "疾風"
        };

        private static readonly string[] WeaponTypes =
        {
            "短劍", "長劍", "斧", "法杖", "弓", "匕首", "槍", "錘"
        };

        private static readonly string[] ArmorTypes =
        {
            "皮甲", "鎖甲", "長袍", "盾牌", "斗篷"
        };

        private static readonly string[] Suffixes =
        {
            "哥布林", "之牙", "的低語", "守護者", "旅人", "地城", "遺跡", "初心者"
        };

        public static int AttackCap(int depth)
        {
            return 2 + Math.Max(1, depth) * 2;
        }

        public static int DefenseCap(int depth)
        {
            return 1 + Math.Max(1, depth) * 2;
        }

        public static int HealCap(int depth)
        {
            return 10 + Math.Max(1, depth) * 4;
        }

        public static Item CreatePotion(int depth)
        {
            var heal = Math.Min(12 + depth * 2, HealCap(depth));
            return new Item
            {
                Name = depth >= 3 ? "濃縮治療藥水" : "治療藥水",
                Kind = ItemKind.Potion,
                HealAmount = heal,
                Depth = depth,
                Source = "local"
            };
        }

        public static Item RollEquipment(Random rng, int depth)
        {
            if (rng == null)
            {
                throw new ArgumentNullException(nameof(rng));
            }

            depth = Math.Max(1, depth);
            var weapon = rng.Next(100) < 65;
            var prefix = Prefixes[rng.Next(Prefixes.Length)];
            var attr = Attributes[rng.Next(Attributes.Length)];
            var suffix = Suffixes[rng.Next(Suffixes.Length)];
            if (weapon)
            {
                var type = WeaponTypes[rng.Next(WeaponTypes.Length)];
                var cap = AttackCap(depth);
                var bonus = 1 + rng.Next(cap);
                if (bonus > cap)
                {
                    bonus = cap;
                }

                return new Item
                {
                    Name = prefix + attr + type + "・" + suffix,
                    Kind = ItemKind.Weapon,
                    AtkBonus = bonus,
                    Depth = depth,
                    Source = "local"
                };
            }
            else
            {
                var type = ArmorTypes[rng.Next(ArmorTypes.Length)];
                var cap = DefenseCap(depth);
                var bonus = 1 + rng.Next(cap);
                if (bonus > cap)
                {
                    bonus = cap;
                }

                return new Item
                {
                    Name = prefix + attr + type + "・" + suffix,
                    Kind = ItemKind.Armor,
                    DefBonus = bonus,
                    Depth = depth,
                    Source = "local"
                };
            }
        }

        public static Item RollDrop(Random rng, int depth)
        {
            if (rng.Next(100) < 35)
            {
                return CreatePotion(depth);
            }

            return RollEquipment(rng, depth);
        }

        /// <summary>將任意來源的裝備數值夾在深度上限內，防止客戶端或外部 AI 灌數值。</summary>
        public static void ClampToDepth(Item item)
        {
            if (item == null)
            {
                return;
            }

            var depth = Math.Max(1, item.Depth);
            if (item.Kind == ItemKind.Weapon)
            {
                item.AtkBonus = Clamp(item.AtkBonus, 0, AttackCap(depth));
                item.DefBonus = 0;
            }
            else if (item.Kind == ItemKind.Armor)
            {
                item.DefBonus = Clamp(item.DefBonus, 0, DefenseCap(depth));
                item.AtkBonus = 0;
            }
            else if (item.Kind == ItemKind.Potion)
            {
                item.HealAmount = Clamp(item.HealAmount, 1, HealCap(depth));
            }
        }

        private static int Clamp(int value, int min, int max)
        {
            if (value < min)
            {
                return min;
            }

            if (value > max)
            {
                return max;
            }

            return value;
        }
    }
}
