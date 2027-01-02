using System;
using System.Linq;
using System.Collections.Generic;

namespace Game.Core
{
    /// <summary>
    /// Shared target matcher for every command that names a thing or a player.
    /// A target may be any case-insensitive prefix of an id or of any word of the English name, from the first letter
    /// through the full id. When several entries match, list order wins.
    /// An optional trailing number selects the Nth match; index 1 is the first.
    /// </summary>
    public static class TargetResolver
    {
        internal sealed class Pin
        {
            public string Argument = "";
            public List<object> Objects = new List<object>();
            public MonsterSpawn? Creature;

            public bool Matches(object entry)
            {
                foreach (var o in Objects)
                    if (ReferenceEquals(o, entry)) return true;
                if (Creature != null && entry is BattleUnit unit && unit.IsMonster &&
                    !string.IsNullOrEmpty(Creature.PlacementId) &&
                    unit.PlacementId == Creature.PlacementId &&
                    string.Equals(unit.TemplateId, Creature.TemplateId, StringComparison.OrdinalIgnoreCase))
                    return true;
                return false;
            }
        }

        [ThreadStatic]
        internal static List<Pin>? CurrentPins;

        internal static Pin? FindPin(string? argument)
        {
            var pins = CurrentPins;
            if (pins == null || argument == null) return null;
            return pins.FirstOrDefault(p => string.Equals(p.Argument, argument.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        public sealed class Match<T> where T : class
        {
            public T? Value { get; set; }
            public bool Success { get; set; }
            public string Error { get; set; } = "";
            public int MatchCount { get; set; }
            public int Index { get; set; } = 1;
            public string Prefix { get; set; } = "";
        }

        public static void ParseArgument(string? argument, out string prefix, out int index)
        {
            prefix = "";
            index = 1;
            var text = (argument ?? "").Trim();
            if (text.Length == 0)
            {
                return;
            }

            var dot = text.IndexOf('.');
            int ordinal;
            if (dot > 0 && dot < text.Length - 1 &&
                text.Substring(0, dot).All(ch => ch >= '0' && ch <= '9') &&
                int.TryParse(text.Substring(0, dot), out ordinal))
            {
                index = ordinal;
                prefix = text.Substring(dot + 1).Trim();
                if (prefix.Length == 0) prefix = text;
                return;
            }

            var parts = text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            int n;
            if (parts.Length >= 2 && int.TryParse(parts[parts.Length - 1], out n))
            {
                index = n;
                prefix = string.Join(" ", parts, 0, parts.Length - 1);
                return;
            }

            prefix = text;
        }

        public static bool MatchesPrefix(string? id, string prefix)
        {
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(prefix))
            {
                return false;
            }

            if (id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            // A later word starts another possible match, including consecutive words of the full name.
            for (var i = 1; i < id.Length; i++)
            {
                if (!IsWordSeparator(id[i - 1]) || IsWordSeparator(id[i])) continue;
                if (id.Length - i >= prefix.Length &&
                    string.Compare(id, i, prefix, 0, prefix.Length, StringComparison.OrdinalIgnoreCase) == 0)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsWordSeparator(char ch)
        {
            return char.IsWhiteSpace(ch) || ch == '-' || ch == '_' || ch == '+' ||
                   ch == '(' || ch == ')' || ch == '[' || ch == ']' || ch == ',' || ch == '/' || ch == ':';
        }

        private static IEnumerable<string> EnglishNameWords(string? name)
        {
            if (string.IsNullOrWhiteSpace(name)) yield break;
            var plain = ColorMarkup.Strip(name);
            if (IsEnglishId(plain))
            {
                yield return plain;
                yield break;
            }
            var start = -1;
            for (var i = 0; i <= plain.Length; i++)
            {
                var ascii = i < plain.Length &&
                    ((plain[i] >= 'a' && plain[i] <= 'z') || (plain[i] >= 'A' && plain[i] <= 'Z'));
                if (ascii && start < 0) start = i;
                if (!ascii && start >= 0)
                {
                    yield return plain.Substring(start, i - start);
                    start = -1;
                }
            }
        }

        public static bool MatchesAny(IEnumerable<string> ids, string prefix)
        {
            if (ids == null || string.IsNullOrEmpty(prefix))
            {
                return false;
            }

            foreach (var id in ids)
            {
                if (MatchesPrefix(id, prefix))
                {
                    return true;
                }
            }

            return false;
        }

        public static List<T> Collect<T>(IList<T> ordered, Func<T, IEnumerable<string>> idsOf, string prefix) where T : class
        {
            var matches = new List<T>();
            if (ordered == null || idsOf == null || string.IsNullOrEmpty(prefix))
            {
                return matches;
            }

            for (var i = 0; i < ordered.Count; i++)
            {
                var item = ordered[i];
                if (item != null && MatchesAny(idsOf(item), prefix))
                {
                    matches.Add(item);
                }
            }

            return matches;
        }

        public static Match<T> Resolve<T>(
            IList<T> ordered,
            Func<T, IEnumerable<string>> idsOf,
            string? argument,
            string? lang) where T : class
        {
            var result = new Match<T>();
            var pins = CurrentPins;
            if (pins != null && argument != null)
            {
                foreach (var pin in pins)
                {
                    if (!string.Equals(pin.Argument, argument.Trim(), StringComparison.OrdinalIgnoreCase)) continue;
                    ParseArgument(argument, out var pinnedPrefix, out var pinnedIndex);
                    result.Prefix = pinnedPrefix;
                    result.Index = pinnedIndex;
                    if (ordered != null)
                    {
                        foreach (var entry in ordered)
                        {
                            if (entry != null && pin.Matches(entry))
                            {
                                result.Value = entry;
                                result.Success = true;
                                result.MatchCount = 1;
                                return result;
                            }
                        }
                    }
                    result.Error = Loc.F(lang, "error.noMatch", pinnedPrefix);
                    return result;
                }
            }

            string prefix;
            int index;
            ParseArgument(argument, out prefix, out index);
            result.Prefix = prefix;
            result.Index = index;

            if (string.IsNullOrWhiteSpace(prefix))
            {
                result.Error = Loc.T(lang, "error.needTarget");
                return result;
            }

            var fullLabel = FindDisplayedCreature(ordered, argument);
            if (fullLabel != null)
            {
                result.Value = fullLabel;
                result.Success = true;
                result.MatchCount = 1;
                return result;
            }

            var matches = Collect(ordered, idsOf, prefix);
            result.MatchCount = matches.Count;
            if (matches.Count == 0)
            {
                result.Error = Loc.F(lang, "error.noMatch", string.IsNullOrWhiteSpace(argument) ? prefix : argument!.Trim());
                return result;
            }

            if (index < 1 || index > matches.Count)
            {
                result.Error = Loc.F(lang, "error.badIndex", prefix, index, matches.Count);
                return result;
            }

            result.Value = matches[index - 1];
            result.Success = true;
            return result;
        }

        public static IEnumerable<string> ItemIds(Item item)
        {
            if (item == null)
            {
                yield break;
            }

            if (!string.IsNullOrEmpty(item.ShortId))
            {
                yield return item.ShortId;
            }

            if (!string.IsNullOrEmpty(item.Name))
            {
                yield return item.Name;
            }
            else
            {
                var template = EffectCatalog.Items.FirstOrDefault(t => string.Equals(t.Id, item.ShortId, StringComparison.OrdinalIgnoreCase));
                if (template != null && !string.IsNullOrWhiteSpace(template.Name)) yield return template.Name;
            }
            if (item.Kind == ItemKind.Food)
            {
                var food = EffectCatalog.Foods?.Find(item.ShortId ?? "");
                if (food != null && IsEnglishId(food.En)) yield return food.En;
            }

            foreach (var word in EffectText.VisibleWords(item.Modifiers))
            {
                yield return word;
            }

            foreach (var word in EffectText.EnchantmentWords(item.Enchantments))
            {
                yield return word;
            }

            var grade = EffectCatalog.Quality.Find(item.QualityId);
            if (grade != null)
            {
                yield return grade.En;
                yield return grade.Id;
            }

            if (!string.IsNullOrWhiteSpace(item.ScrollKind))
            {
                yield return "scroll";
            }

            if (!string.IsNullOrWhiteSpace(item.GemId))
            {
                yield return item.GemId;
                yield return "gem";
            }

            if (item.Kind == ItemKind.Potion)
            {
                yield return "potion";
            }
            else if (item.Kind == ItemKind.Weapon)
            {
                yield return "weapon";
            }
            else if (item.Kind == ItemKind.Armor)
            {
                yield return "armor";
            }
            else if (item.Kind == ItemKind.Misc)
            {
                yield return "misc";
            }
        }

        public static IEnumerable<string> ChestIds(Chest chest)
        {
            if (chest == null)
            {
                yield break;
            }

            yield return string.IsNullOrWhiteSpace(chest.Id) ? "chest" : chest.Id;
            yield return "chest";
            foreach (var name in EnglishNameWords(chest.Name)) yield return name;
            foreach (var word in EffectText.VisibleWords(chest.Modifiers))
            {
                yield return word;
            }
        }

        public static IEnumerable<string> CorpseIds(Corpse corpse)
        {
            if (corpse == null)
            {
                yield break;
            }

            yield return "corpse";
            if (!string.IsNullOrEmpty(corpse.TemplateId))
            {
                yield return corpse.TemplateId;
                yield return corpse.TemplateId + "-corpse";
            }
            foreach (var name in EnglishNameWords(corpse.Name)) yield return name;
            if (string.IsNullOrWhiteSpace(corpse.Name) && !string.IsNullOrEmpty(corpse.TemplateId))
            {
                foreach (var name in EnglishNameWords(Loc.MonsterName("en", corpse.TemplateId))) yield return name;
            }
            foreach (var word in EffectText.VisibleWords(corpse.Modifiers)) yield return word;
        }

        private static T? FindDisplayedCreature<T>(IList<T>? ordered, string? argument) where T : class
        {
            if (ordered == null || string.IsNullOrWhiteSpace(argument)) return null;
            var text = ColorMarkup.Strip(argument!).Trim();
            if (text.IndexOf('(') < 0 && text.IndexOf('（') < 0)
            {
                if (!text.Any(ch => ch > 127)) return null;
            }
            var count = ordered.Count;
            for (var i = 0; i < count; i++)
            {
                if (!(ordered[i] is MonsterSpawn m)) continue;
                var index = 1;
                var same = 0;
                var id = EntityLabel.CreatureId(m);
                for (var j = 0; j < count; j++)
                {
                    if (ordered[j] is MonsterSpawn other &&
                        string.Equals(EntityLabel.CreatureId(other), id, StringComparison.OrdinalIgnoreCase))
                    {
                        same++;
                        if (j <= i) index++;
                    }
                }

                foreach (var lang in new[] { "en", "zh-TW" })
                {
                    var labels = new[]
                    {
                        ColorMarkup.Strip(EntityLabel.Creature(m, lang, 1, 1)),
                        ColorMarkup.Strip(EntityLabel.Creature(m, lang, index, Math.Max(2, same))),
                        ColorMarkup.Strip(lang == "en" ? EffectText.EnglishCreatureName(m) : EffectText.ChineseCreatureName(m)),
                        LegacyCreatureLabel(m, lang, index, same)
                    };
                    foreach (var label in labels)
                    {
                        if (string.Equals(text, label, StringComparison.OrdinalIgnoreCase)) return ordered[i];
                        var token = label.IndexOf("(" + id, StringComparison.OrdinalIgnoreCase);
                        if (token >= 0)
                        {
                            var close = label.IndexOf(')', token);
                            if (close > token && string.Equals(text, label.Substring(0, close + 1), StringComparison.OrdinalIgnoreCase))
                                return ordered[i];
                        }
                    }
                    if (lang == "zh-TW" && !string.IsNullOrWhiteSpace(m.ZhName) &&
                        string.Equals(text, m.ZhName, StringComparison.OrdinalIgnoreCase))
                        return ordered[i];
                }
            }
            return null;
        }

        private static string LegacyCreatureLabel(MonsterSpawn m, string lang, int index, int same)
        {
            var english = EffectText.EnglishCreatureName(m);
            var name = Loc.IsChinese(lang) ? EffectText.ChineseCreatureName(m) + " (" + english + ")" : english;
            var id = EntityLabel.CreatureId(m);
            return ColorMarkup.Strip(name + " (" + (same > 1 ? id + " " + index : id) + ")");
        }

        public static IEnumerable<string> MonsterIds(MonsterSpawn monster)
        {
            if (monster == null)
            {
                yield break;
            }

            if (!string.IsNullOrEmpty(monster.TemplateId))
            {
                yield return monster.TemplateId;
            }

            foreach (var word in EffectText.VisibleWords(monster.Modifiers))
            {
                yield return word;
            }

            if (string.IsNullOrWhiteSpace(monster.Name))
            {
                if (!string.IsNullOrEmpty(monster.TemplateId))
                    foreach (var name in EnglishNameWords(Loc.MonsterName("en", monster.TemplateId))) yield return name;
            }
            else
            {
                foreach (var name in EnglishNameWords(monster.Name)) yield return name;
            }

            if (monster.Aliases != null)
            {
                foreach (var alias in monster.Aliases)
                {
                    if (IsEnglishId(alias))
                    {
                        yield return alias;
                    }
                }
            }

            foreach (var alias in Loc.MonsterAliases(monster.TemplateId))
            {
                if (IsEnglishId(alias))
                {
                    yield return alias;
                }
            }
        }

        public static IEnumerable<string> UnitIds(BattleUnit unit)
        {
            if (unit == null)
            {
                yield break;
            }

            if (!string.IsNullOrEmpty(unit.TemplateId))
            {
                yield return unit.TemplateId;
            }

            if (!string.IsNullOrEmpty(unit.DisplayName))
            {
                yield return unit.DisplayName;
            }

            if (!string.IsNullOrEmpty(unit.Id))
            {
                yield return unit.Id;
            }

            if (!string.IsNullOrEmpty(unit.OwnerPlayerName))
            {
                yield return unit.OwnerPlayerName;
            }

            if (unit.IsMonster)
            {
                if (string.IsNullOrWhiteSpace(unit.DisplayName) && !string.IsNullOrEmpty(unit.TemplateId))
                    foreach (var name in EnglishNameWords(Loc.MonsterName("en", unit.TemplateId))) yield return name;
                foreach (var word in EffectText.VisibleWords(unit.Modifiers)) yield return word;
                foreach (var alias in Loc.MonsterAliases(unit.TemplateId))
                {
                    if (IsEnglishId(alias))
                    {
                        yield return alias;
                    }
                }
            }
        }

        public static bool IsEnglishId(string? text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }

            for (var i = 0; i < text.Length; i++)
            {
                if (text[i] > 127)
                {
                    return false;
                }
            }

            return true;
        }

        public static IEnumerable<string> PlayerIds(PlayerState player)
        {
            if (player == null)
            {
                yield break;
            }

            yield return player.Name;
        }

        public static IEnumerable<string> NameIds(string name)
        {
            yield return name ?? "";
        }
    }
}
