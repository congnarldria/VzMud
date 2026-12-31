using System;
using System.Collections.Generic;

namespace Game.Core
{
    /// <summary>
    /// Shared target matcher for every command that names a thing or a player.
    /// A target may be any case-insensitive prefix of an id, from the first letter
    /// through the full id. When several entries match, list order wins.
    /// An optional trailing number selects the Nth match; index 1 is the first.
    /// </summary>
    public static class TargetResolver
    {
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

            return id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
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

            if (item.Kind == ItemKind.Potion)
            {
                yield return "potion";
                yield return "藥水";
                yield return "治疗药水";
                yield return "治療藥水";
            }
            else if (item.Kind == ItemKind.Weapon)
            {
                yield return "weapon";
                yield return "武器";
            }
            else if (item.Kind == ItemKind.Armor)
            {
                yield return "armor";
                yield return "防具";
            }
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

            if (!string.IsNullOrEmpty(monster.Name))
            {
                yield return monster.Name;
            }

            foreach (var alias in Loc.MonsterAliases(monster.TemplateId))
            {
                yield return alias;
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
                foreach (var alias in Loc.MonsterAliases(unit.TemplateId))
                {
                    yield return alias;
                }
            }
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
