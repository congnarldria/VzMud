using System;
using System.Collections.Generic;

namespace Game.Core
{
    /// <summary>Display labels whose parenthetical id is exactly what the target resolver accepts.</summary>
    public static class EntityLabel
    {
        public static string ItemId(Item item)
        {
            if (item == null)
            {
                return "item";
            }

            if (!string.IsNullOrWhiteSpace(item.ShortId))
            {
                return item.ShortId;
            }

            return string.IsNullOrWhiteSpace(item.Name) ? "item" : item.Name;
        }

        public static string CreatureId(MonsterSpawn spawn)
        {
            if (spawn == null)
            {
                return "monster";
            }

            return string.IsNullOrWhiteSpace(spawn.TemplateId) ? "monster" : spawn.TemplateId;
        }

        public static string Format(string displayName, string id, int index, int sameCount)
        {
            var token = sameCount > 1 ? id + " " + index : id;
            var name = string.IsNullOrWhiteSpace(displayName) ? id : displayName;
            return name + " (" + token + ")";
        }

        public static string Item(Item item, string lang, int index, int sameCount)
        {
            var english = EffectText.EnglishItemName(item);
            string display;
            if (Loc.IsChinese(lang))
            {
                display = EffectText.ChineseItemName(item) + " (" + english + ")";
            }
            else
            {
                display = english;
            }

            if (item.Kind == ItemKind.Weapon)
            {
                display += Loc.IsChinese(lang) ? "（武器 攻擊+" + item.AtkBonus + "）" : " (weapon ATK+" + item.AtkBonus + ")";
            }
            else if (item.Kind == ItemKind.Armor)
            {
                display += Loc.IsChinese(lang) ? "（防具 防禦+" + item.DefBonus + "）" : " (armor DEF+" + item.DefBonus + ")";
            }
            else if (item.Kind == ItemKind.Potion)
            {
                display += Loc.IsChinese(lang) ? "（回復 " + item.HealAmount + " HP）" : " (restores " + item.HealAmount + " HP)";
            }

            display += EffectText.SocketMark(item);
            var label = Format(display, ItemId(item), index, sameCount) + EffectText.TagsForItem(item, lang);
            return ColorMarkup.Wrap("item", label);
        }

        public static string Creature(MonsterSpawn spawn, string lang, int index, int sameCount)
        {
            var english = EffectText.EnglishCreatureName(spawn);
            var display = Loc.IsChinese(lang)
                ? EffectText.ChineseCreatureName(spawn) + " (" + english + ")"
                : english;
            var kind = string.Equals(spawn.Kind, "npc", StringComparison.OrdinalIgnoreCase) ? "npc" : "monster";
            return ColorMarkup.Wrap(kind, Format(display, CreatureId(spawn), index, sameCount) + EffectText.TagsForCreatureStatuses(spawn.Statuses, lang));
        }

        public static string Player(string name)
        {
            return ColorMarkup.Wrap("player", name ?? "");
        }

        public static string JoinCreatures(IList<MonsterSpawn> list, string lang)
        {
            var parts = new List<string>();
            for (var i = 0; i < list.Count; i++)
            {
                var id = CreatureId(list[i]);
                var same = 0;
                var index = 0;
                for (var j = 0; j < list.Count; j++)
                {
                    if (string.Equals(CreatureId(list[j]), id, StringComparison.OrdinalIgnoreCase))
                    {
                        same++;
                        if (j <= i)
                        {
                            index++;
                        }
                    }
                }

                parts.Add(Creature(list[i], lang, index, same));
            }

            return string.Join(", ", parts);
        }

        public static string Corpse(Corpse corpse, string lang, int index, int sameCount)
        {
            var id = string.IsNullOrWhiteSpace(corpse.TemplateId) ? "corpse" : corpse.TemplateId;
            var display = string.IsNullOrWhiteSpace(corpse.Name) ? Loc.MonsterName(lang, id) : corpse.Name;
            if (Loc.IsChinese(lang) && !string.IsNullOrWhiteSpace(corpse.TemplateId))
            {
                var localized = Loc.MonsterName(lang, corpse.TemplateId);
                if (!string.IsNullOrWhiteSpace(localized) && localized != "monster." + corpse.TemplateId)
                {
                    display = localized;
                }
            }

            display = display + " corpse";
            return ColorMarkup.Wrap("monster", Format(display, id, index, sameCount));
        }

        public static string JoinCorpses(IList<Corpse> list, string lang)
        {
            var parts = new List<string>();
            for (var i = 0; i < list.Count; i++)
            {
                var id = string.IsNullOrWhiteSpace(list[i].TemplateId) ? "corpse" : list[i].TemplateId;
                var same = 0;
                var index = 0;
                for (var j = 0; j < list.Count; j++)
                {
                    var other = string.IsNullOrWhiteSpace(list[j].TemplateId) ? "corpse" : list[j].TemplateId;
                    if (string.Equals(other, id, StringComparison.OrdinalIgnoreCase))
                    {
                        same++;
                        if (j <= i)
                        {
                            index++;
                        }
                    }
                }

                parts.Add(Corpse(list[i], lang, index, same));
            }

            return string.Join(", ", parts);
        }

        public static string ChestId(Chest chest)
        {
            if (chest == null || string.IsNullOrWhiteSpace(chest.Id))
            {
                return "chest";
            }

            return chest.Id;
        }

        public static string ChestName(Chest chest, string lang)
        {
            if (chest == null)
            {
                return Loc.T(lang, "chest.name");
            }

            var english = EffectText.EnglishChestName(chest);
            if (Loc.IsChinese(lang))
            {
                return EffectText.ChineseChestName(chest) + " (" + english + ")";
            }

            return english;
        }

        public static string Chest(Chest chest, string lang, int index, int sameCount)
        {
            var label = Format(ChestName(chest, lang), ChestId(chest), index, sameCount);
            if (chest != null && chest.Opened)
            {
                var state = chest.IsEmpty ? Loc.T(lang, "look.chestEmpty") : Loc.T(lang, "look.chestOpen");
                label = label + " " + ColorMarkup.Wrap("dim", "(" + state + ")");
                return ColorMarkup.Wrap("dim", ColorMarkup.Wrap("container", label));
            }

            return ColorMarkup.Wrap("container", label);
        }

        public static string JoinChests(IList<Chest> list, string lang)
        {
            var parts = new List<string>();
            for (var i = 0; i < list.Count; i++)
            {
                var id = ChestId(list[i]);
                var same = 0;
                var index = 0;
                for (var j = 0; j < list.Count; j++)
                {
                    if (string.Equals(ChestId(list[j]), id, StringComparison.OrdinalIgnoreCase))
                    {
                        same++;
                        if (j <= i)
                        {
                            index++;
                        }
                    }
                }

                parts.Add(Chest(list[i], lang, index, same));
            }

            return string.Join(", ", parts);
        }

        public static string JoinItems(IList<Item> list, string lang)
        {
            var parts = new List<string>();
            for (var i = 0; i < list.Count; i++)
            {
                var id = ItemId(list[i]);
                var same = 0;
                var index = 0;
                for (var j = 0; j < list.Count; j++)
                {
                    if (string.Equals(ItemId(list[j]), id, StringComparison.OrdinalIgnoreCase))
                    {
                        same++;
                        if (j <= i)
                        {
                            index++;
                        }
                    }
                }

                parts.Add(Item(list[i], lang, index, same));
            }

            return string.Join(", ", parts);
        }
    }
}
