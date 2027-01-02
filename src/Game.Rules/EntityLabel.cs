using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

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

        private static readonly Regex NameGroup = new Regex(@"[ \t]*[\(（]([^()（）\r\n]*)[\)）]", RegexOptions.Compiled);
        private static readonly Regex LabelTail = new Regex(@"^(?:[ \t]*(?:\+[0-9]+|\[[^\[\]]*\]|<[0-9]+/[0-9]+>|[\(（][^()（）]*[\)）]))*[ \t]*$", RegexOptions.Compiled);

        /// <summary>Removes name, id and kind annotations already present in a base name, preserving other tags.</summary>
        public static string BaseName(string? displayName, string? id, params string?[] aliases)
        {
            return CleanBaseName(displayName, id, aliases, true);
        }

        private static string CleanBaseName(string? displayName, string? id, string?[] aliases, bool normalizeAliases)
        {
            var name = displayName ?? "";
            if (name.IndexOf('(') < 0 && name.IndexOf('（') < 0) return name;

            var plain = new StringBuilder();
            var positions = new List<int>();
            for (var i = 0; i < name.Length; i++)
            {
                if (name[i] == ColorMarkup.Start)
                {
                    var mid = name.IndexOf(ColorMarkup.Mid, i + 1);
                    if (mid >= 0) { i = mid; continue; }
                }
                plain.Append(name[i]);
                positions.Add(i);
            }
            var text = plain.ToString();
            var remove = new HashSet<int>();
            foreach (Match m in NameGroup.Matches(text))
            {
                var value = m.Groups[1].Value.Trim();
                var duplicate = !string.IsNullOrWhiteSpace(id) && SameName(value, id!);
                if (!duplicate && !string.IsNullOrWhiteSpace(id) &&
                    value.StartsWith(id + " ", StringComparison.OrdinalIgnoreCase))
                {
                    var number = value.Substring(id!.Length + 1);
                    duplicate = number.Length > 0 && number.All(char.IsDigit);
                }
                foreach (var alias in aliases)
                {
                    if (string.IsNullOrWhiteSpace(alias)) continue;
                    var plainAlias = ColorMarkup.Strip(alias).Trim();
                    if (SameName(value, plainAlias)) duplicate = true;
                    else if (normalizeAliases && (plainAlias.IndexOf('(') >= 0 || plainAlias.IndexOf('（') >= 0))
                    {
                        var bareAlias = CleanBaseName(plainAlias, id, aliases, false).Trim();
                        if (bareAlias.Length > 0 && SameName(value, bareAlias)) duplicate = true;
                    }
                }
                if (!duplicate || !LabelTail.IsMatch(text.Substring(m.Index + m.Length))) continue;
                for (var k = m.Index; k < m.Index + m.Length; k++) remove.Add(positions[k]);
            }
            if (remove.Count == 0) return name;
            var result = new StringBuilder();
            for (var i = 0; i < name.Length; i++)
                if (!remove.Contains(i)) result.Append(name[i]);
            var cleaned = result.ToString();
            return string.IsNullOrWhiteSpace(ColorMarkup.Strip(cleaned)) ? name : cleaned.TrimStart();
        }

        private static bool SameName(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        public static string Format(string displayName, string id, int index, int sameCount)
        {
            return FormatNamed(displayName, id, index, sameCount);
        }

        private static string FormatNamed(string displayName, string id, int index, int sameCount, params string?[] aliases)
        {
            var token = sameCount > 1 ? id + " " + index : id;
            var name = string.IsNullOrWhiteSpace(displayName) ? id : BaseName(displayName, id, aliases);
            return name + "(" + token + ")";
        }

        public static string Item(Item item, string lang, int index, int sameCount)
        {
            var english = EffectText.EnglishItemName(item);
            var zh = Loc.IsChinese(lang);
            var display = zh ? EffectText.ChineseItemName(item) : english;
            var id = ItemId(item);
            var aliases = new[] { english, item.Name, item.Kind.ToString() };
            display = BaseName(display, id, aliases);

            var details = "";
            if (item.Kind == ItemKind.Weapon)
            {
                details += zh ? "（武器 攻擊+" + item.AtkBonus + "）" : " (weapon ATK+" + item.AtkBonus + ")";
            }
            else if (item.Kind == ItemKind.Armor)
            {
                details += zh ? "（防具 防禦+" + item.DefBonus + "）" : " (armor DEF+" + item.DefBonus + ")";
            }
            else if (item.Kind == ItemKind.Potion)
            {
                details += zh ? "（回復 " + item.HealAmount + " HP）" : " (restores " + item.HealAmount + " HP)";
            }

            details += EffectText.SocketMark(item);
            var label = FormatNamed(display, id, index, sameCount, aliases) + details + EffectText.TagsForItem(item, lang);
            return ColorMarkup.Wrap("item", label);
        }

        public static string Creature(MonsterSpawn spawn, string lang, int index, int sameCount)
        {
            var english = EffectText.EnglishCreatureName(spawn);
            var display = Loc.IsChinese(lang) ? EffectText.ChineseCreatureName(spawn) : english;
            var kind = string.Equals(spawn.Kind, "npc", StringComparison.OrdinalIgnoreCase) ? "npc" : "monster";
            return ColorMarkup.Wrap(kind, FormatNamed(display, CreatureId(spawn), index, sameCount, english, spawn.Name) + EffectText.TagsForCreatureStatuses(spawn.Statuses, lang));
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

            display = BaseName(display, id, Loc.MonsterName("en", id)) + " corpse";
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
            var name = Loc.IsChinese(lang) ? EffectText.ChineseChestName(chest) : english;
            return BaseName(name, ChestId(chest), english, chest.Name);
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
