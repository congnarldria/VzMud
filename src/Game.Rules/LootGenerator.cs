using System;
using System.Collections.Generic;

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

        private static readonly string[] WeaponZh =
        {
            "短劍", "長劍", "斧頭", "法杖", "弓", "匕首", "長矛", "戰錘"
        };

        private static readonly string[] ArmorZh =
        {
            "皮甲", "鎖甲", "法袍", "盾牌", "斗篷"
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
            var fancyChance = EffectCatalog.Modifiers.GeneratedItemNameChance;
            var fancy = fancyChance > 0 && rng.NextDouble() < fancyChance;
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
                    Name = fancy ? prefix + " " + attr + " " + WeaponTypes[typeIndex] + " " + suffix : WeaponTypes[typeIndex],
                    ZhName = fancy ? "" : WeaponZh[typeIndex],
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
                    Name = fancy ? prefix + " " + attr + " " + ArmorTypes[typeIndex] + " " + suffix : ArmorTypes[typeIndex],
                    ZhName = fancy ? "" : ArmorZh[typeIndex],
                    ShortId = ArmorIds[typeIndex],
                    Kind = ItemKind.Armor,
                    DefBonus = bonus,
                    Depth = depth,
                    Source = "local"
                };
            }
        }

        public static Item FromTemplate(ItemTemplate template, int depth)
        {
            if (template == null)
            {
                throw new ArgumentNullException(nameof(template));
            }

            var kind = ItemKind.Misc;
            if (string.Equals(template.Kind, "weapon", StringComparison.OrdinalIgnoreCase))
            {
                kind = ItemKind.Weapon;
            }
            else if (string.Equals(template.Kind, "armor", StringComparison.OrdinalIgnoreCase))
            {
                kind = ItemKind.Armor;
            }
            else if (string.Equals(template.Kind, "potion", StringComparison.OrdinalIgnoreCase))
            {
                kind = ItemKind.Potion;
            }

            var item = new Item
            {
                Name = template.Name,
                ZhName = template.Zh ?? "",
                ShortId = template.Id,
                Kind = kind,
                AtkBonus = template.AtkBonus,
                DefBonus = template.DefBonus,
                HealAmount = template.HealAmount,
                Depth = Math.Max(1, depth),
                Source = "drop",
                ScrollKind = template.ScrollKind ?? "",
                ScrollEnchantId = template.ScrollEnchantId ?? "",
                ScrollGear = template.ScrollGear ?? "",
                GearType = template.GearType ?? "",
                Classes = template.Classes != null ? new List<string>(template.Classes) : new List<string>()
            };
            ClampToDepth(item);
            EffectRuntime.StoreBases(item);
            return item;
        }

        public static Item FinishDrop(Random rng, ContentPack pack, ItemTemplate template, int depth)
        {
            if (template != null && pack != null && pack.Gems != null && pack.Gems.FindGem(template.Id) != null)
            {
                var gem = EffectRuntime.MakeGem(rng, template.Id);
                gem.Depth = Math.Max(1, depth);
                return gem;
            }

            var item = FromTemplate(template, depth);
            EffectRuntime.FinishItem(rng, item);
            return item;
        }

        public static void RollMonsterLoot(Random rng, ContentPack pack, NpcTemplate? template, int depth, Corpse corpse)
        {
            if (rng == null)
            {
                throw new ArgumentNullException(nameof(rng));
            }

            if (corpse == null)
            {
                throw new ArgumentNullException(nameof(corpse));
            }

            if (template == null)
            {
                corpse.Gold += 4 + rng.Next(6);
                corpse.Items.Add(RollDrop(rng, depth));
                return;
            }

            if (template.GoldChance > 0 && rng.NextDouble() < template.GoldChance)
            {
                var min = Math.Max(0, template.GoldMin);
                var max = Math.Max(min, template.GoldMax);
                corpse.Gold += min + (max > min ? rng.Next(max - min + 1) : 0);
            }

            if (template.Drops == null)
            {
                return;
            }

            for (var i = 0; i < template.Drops.Count; i++)
            {
                var drop = template.Drops[i];
                if (drop.Chance <= 0 || rng.NextDouble() >= drop.Chance)
                {
                    continue;
                }

                var itemTemplate = pack != null ? pack.FindItem(drop.ItemId) : null;
                if (itemTemplate == null)
                {
                    continue;
                }

                var min = drop.MinCount < 1 ? 1 : drop.MinCount;
                var max = drop.MaxCount < min ? min : drop.MaxCount;
                var count = min + (max > min ? rng.Next(max - min + 1) : 0);
                for (var n = 0; n < count; n++)
                {
                    corpse.Items.Add(FinishDrop(rng, pack, itemTemplate, depth));
                }
            }
        }

        public static void RollChestLoot(Random rng, ContentPack pack, int depth, Chest chest)
        {
            if (rng == null)
            {
                throw new ArgumentNullException(nameof(rng));
            }

            if (chest == null)
            {
                throw new ArgumentNullException(nameof(chest));
            }

            chest.Items.Clear();
            chest.Gold = 0;
            var goldMul = EffectRuntime.ChestGoldMul(chest);
            var world = pack != null ? pack.World : null;
            if (world == null)
            {
                world = ContentPack.CreateDefaultWorld();
            }

            if (world.ChestGoldChance > 0 && rng.NextDouble() < world.ChestGoldChance)
            {
                var min = Math.Max(0, world.ChestGoldMin);
                var max = Math.Max(min, world.ChestGoldMax);
                chest.Gold = min + (max > min ? rng.Next(max - min + 1) : 0);
                chest.Gold = Math.Max(0, (int)Math.Round(chest.Gold * goldMul));
            }

            if (world.ChestDrops == null)
            {
                return;
            }

            for (var i = 0; i < world.ChestDrops.Count; i++)
            {
                var drop = world.ChestDrops[i];
                if (drop.Chance <= 0 || rng.NextDouble() >= drop.Chance)
                {
                    continue;
                }

                var itemTemplate = pack != null ? pack.FindItem(drop.ItemId) : null;
                if (itemTemplate == null)
                {
                    continue;
                }

                var min = drop.MinCount < 1 ? 1 : drop.MinCount;
                var max = drop.MaxCount < min ? min : drop.MaxCount;
                var count = min + (max > min ? rng.Next(max - min + 1) : 0);
                for (var n = 0; n < count; n++)
                {
                    chest.Items.Add(FinishDrop(rng, pack, itemTemplate, depth));
                }
            }
        }

        public static Item RollDrop(Random rng, int depth)
        {
            if (rng.Next(100) < 35)
            {
                var potion = CreatePotion(depth);
                EffectRuntime.FinishItem(rng, potion);
                return potion;
            }

            var rolled = RollEquipment(rng, depth);
            EffectRuntime.FinishItem(rng, rolled);
            return rolled;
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
            else if (item.Kind == ItemKind.Misc)
            {
                item.AtkBonus = 0;
                item.DefBonus = 0;
                item.HealAmount = 0;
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
                else
                {
                    item.ShortId = "item";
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
