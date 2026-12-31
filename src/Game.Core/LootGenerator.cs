using System;

namespace Game.Core
{
    /// <summary>
    /// Local affix table: prefix + attribute + item type + suffix.
    /// Stats are capped by dungeon depth so auto-play gear and later AI-named gear stay fair.
    /// </summary>
    public static class LootGenerator
    {
        private static readonly string[] Prefixes =
        {
            "Rusty", "Sharp", "Ancient", "Cursed", "Blessed", "Heavy", "Light", "Broken", "Ornate", "Nameless"
        };

        private static readonly string[] Attributes =
        {
            "Venom", "Flame", "Frost", "Storm", "Holy", "Shadow", "Drain", "Gale"
        };

        private static readonly string[] WeaponTypes =
        {
            "Shortsword", "Longsword", "Axe", "Staff", "Bow", "Dagger", "Spear", "Hammer"
        };

        private static readonly string[] WeaponIds =
        {
            "shortsword", "longsword", "axe", "staff", "bow", "dagger", "spear", "hammer"
        };

        private static readonly string[] ArmorTypes =
        {
            "Leather", "Mail", "Robe", "Shield", "Cloak"
        };

        private static readonly string[] ArmorIds =
        {
            "leather", "mail", "robe", "shield", "cloak"
        };

        private static readonly string[] Suffixes =
        {
            "of the Goblin", "Fang", "Whisper", "Guardian", "Traveler", "Dungeon", "Ruin", "Novice"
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
                Name = depth >= 3 ? Loc.T("en", "item.potionStrong") : Loc.T("en", "item.potion"),
                ShortId = "potion",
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
                var typeIndex = rng.Next(WeaponTypes.Length);
                var cap = AttackCap(depth);
                var bonus = 1 + rng.Next(cap);
                if (bonus > cap)
                {
                    bonus = cap;
                }

                return new Item
                {
                    Name = prefix + " " + attr + " " + WeaponTypes[typeIndex] + " " + suffix,
                    ShortId = WeaponIds[typeIndex],
                    Kind = ItemKind.Weapon,
                    AtkBonus = bonus,
                    Depth = depth,
                    Source = "local"
                };
            }
            else
            {
                var typeIndex = rng.Next(ArmorTypes.Length);
                var cap = DefenseCap(depth);
                var bonus = 1 + rng.Next(cap);
                if (bonus > cap)
                {
                    bonus = cap;
                }

                return new Item
                {
                    Name = prefix + " " + attr + " " + ArmorTypes[typeIndex] + " " + suffix,
                    ShortId = ArmorIds[typeIndex],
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

        /// <summary>Clamp any source of gear to the depth cap so clients or external AI cannot inflate stats.</summary>
        public static void ClampToDepth(Item item)
        {
            if (item == null)
            {
                return;
            }

            EnsureIds(item);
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

        public static void EnsureIds(Item item)
        {
            if (item == null)
            {
                return;
            }

            if (string.IsNullOrEmpty(item.ShortId))
            {
                if (item.Kind == ItemKind.Potion)
                {
                    item.ShortId = "potion";
                }
                else if (item.Kind == ItemKind.Weapon)
                {
                    item.ShortId = "weapon";
                }
                else if (item.Kind == ItemKind.Armor)
                {
                    item.ShortId = "armor";
                }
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
