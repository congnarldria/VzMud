using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Game.Core
{
    public sealed partial class GameWorld
    {
        private sealed class RoomViewEntry
        {
            public MonsterSpawn Creature = null!;
            public string Reference = "";
            public int Start;
            public int End;
        }

        private sealed class RoomView
        {
            public string Player = "";
            public string Location = "";
            public string Text = "";
            public int DescriptionStart = -1;
            public int DescriptionEnd = -1;
            public int ListLine = -1;
            public int ListStart = -1;
            public int PlainLength = 0;
            public List<RoomViewEntry> Entries = new List<RoomViewEntry>();
        }

        private const int RoomViewLimit = 512;
        private readonly Dictionary<string, Dictionary<string, RoomView>> _roomViews =
            new Dictionary<string, Dictionary<string, RoomView>>(StringComparer.OrdinalIgnoreCase);
        private readonly Queue<RoomView> _roomViewOrder = new Queue<RoomView>();

        private static List<string> IndividualCreatureLabels(IList<MonsterSpawn> list, string lang)
        {
            var result = new List<string>();
            for (var i = 0; i < list.Count; i++)
            {
                var id = EntityLabel.CreatureId(list[i]);
                var index = 0;
                var count = 0;
                for (var j = 0; j < list.Count; j++)
                {
                    if (!string.Equals(EntityLabel.CreatureId(list[j]), id, StringComparison.OrdinalIgnoreCase)) continue;
                    count++;
                    if (j <= i) index++;
                }
                result.Add(EntityLabel.Creature(list[i], lang, index, count));
            }
            return result;
        }

        private static bool IsRoomNpc(MonsterSpawn creature)
        {
            return string.Equals(creature.Kind, "npc", StringComparison.OrdinalIgnoreCase);
        }

        // Plain terminal output only loses duplicates when the description itself gives the full labelled name.
        private static bool DescriptionContainsLabel(string description, MonsterSpawn npc, string rendered)
        {
            var plain = ColorMarkup.Strip(rendered);
            var id = EntityLabel.CreatureId(npc);
            var match = System.Text.RegularExpressions.Regex.Match(plain,
                @"\(" + System.Text.RegularExpressions.Regex.Escape(id) + @"(?: [0-9]+)?\)",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (!match.Success) return false;
            var label = plain.Substring(0, match.Index + match.Length);
            var text = ColorMarkup.Strip(description);
            var at = 0;
            while (at <= text.Length - label.Length)
            {
                var found = text.IndexOf(label, at, StringComparison.Ordinal);
                if (found < 0) return false;
                if (WebBoundary(text, found, label.Length))
                {
                    var tail = text.Substring(found + label.Length);
                    if (!tail.StartsWith(" corpse", StringComparison.OrdinalIgnoreCase) &&
                        !tail.StartsWith("屍體", StringComparison.Ordinal))
                        return true;
                }
                at = found + 1;
            }
            return false;
        }

        private static bool TryRoomDescriptionRange(string format, object[] args, string rendered,
            out int start, out int end)
        {
            start = -1;
            end = -1;
            var sb = new StringBuilder();
            for (var i = 0; i < format.Length; i++)
            {
                var ch = format[i];
                if ((ch == '{' || ch == '}') && i + 1 < format.Length && format[i + 1] == ch)
                {
                    sb.Append(ch);
                    i++;
                    continue;
                }
                if (ch == '{')
                {
                    var close = format.IndexOf('}', i + 1);
                    if (close < 0) return false;
                    if (!int.TryParse(format.Substring(i + 1, close - i - 1), out var index) ||
                        index < 0 || index >= args.Length) return false;
                    var value = ColorMarkup.Strip(Convert.ToString(args[index], CultureInfo.CurrentCulture));
                    if (index == 1)
                    {
                        if (start >= 0) return false;
                        start = sb.Length;
                        end = sb.Length + value.Length;
                    }
                    sb.Append(value);
                    i = close;
                    continue;
                }
                sb.Append(ch);
            }
            return start >= 0 && sb.ToString() == ColorMarkup.Strip(rendered);
        }

        private void AppendRoomNpcs(StringBuilder sb, RoomView view, IList<MonsterSpawn> npcs, string lang, string description)
        {
            var labels = IndividualCreatureLabels(npcs, lang);
            var kept = new List<int>();
            for (var i = 0; i < npcs.Count; i++)
            {
                if (IsRoomNpc(npcs[i]) && DescriptionContainsLabel(description, npcs[i], labels[i])) continue;
                kept.Add(i);
            }
            if (kept.Count == 0) return;

            var before = ColorMarkup.Strip(sb.ToString());
            var joined = string.Join(", ", kept.Select(i => labels[i]));
            var line = Loc.F(lang, "look.npcs", joined);
            var plainLine = ColorMarkup.Strip(line);
            var joinedPlain = ColorMarkup.Strip(joined);

            // Use the same numbering as the complete list so remaining duplicates keep their identities.
            sb.AppendLine(line);
            if (view.DescriptionStart < 0) return;

            var format = Loc.T(lang, "look.npcs");
            var prefixEnd = format.IndexOf("{0}", StringComparison.Ordinal);
            if (prefixEnd < 0) return;
            var prefix = format.Substring(0, prefixEnd).Replace("{{", "{").Replace("}}", "}");
            if (!plainLine.StartsWith(prefix + joinedPlain, StringComparison.Ordinal)) return;

            view.ListStart = before.Length;
            view.ListLine = before.Count(ch => ch == '\n');
            var cursor = before.Length + prefix.Length;
            foreach (var i in kept)
            {
                var length = ColorMarkup.Strip(labels[i]).Length;
                view.Entries.Add(new RoomViewEntry
                {
                    Creature = npcs[i],
                    Reference = WebRef(npcs[i]),
                    Start = cursor,
                    End = cursor + length
                });
                cursor += length + 2;
            }
        }

        private sealed class RoomViewAnnotation
        {
            public int Base;
            public RoomView View = null!;
            public HashSet<string> Described = new HashSet<string>(StringComparer.Ordinal);
            public HashSet<string> Tappable = new HashSet<string>(StringComparer.Ordinal);
            public string Id = "";
        }

        private static bool[]? GetRoomViewDeletions(RoomView view, int length, HashSet<string> described,
            List<WebNode> current, List<WebSpan> spans, out bool removeLine)
        {
            removeLine = false;
            var hidden = new bool[view.Entries.Count];
            for (var i = 0; i < view.Entries.Count; i++)
            {
                var entry = view.Entries[i];
                var start = entry.Start - view.ListStart;
                var end = entry.End - view.ListStart;
                if (start < 0 || end > length || start >= end) return null;
                if (!IsRoomNpc(entry.Creature) || !described.Contains(entry.Reference)) continue;
                hidden[i] = current.Any(n => !n.Historical && n.View.Type == "npc" && n.Where == "room" &&
                    n.View.Ref == entry.Reference && ReferenceEquals(n.Source, entry.Creature));
            }

            if (!hidden.Any(h => h)) return null;
            if (hidden.All(h => h))
            {
                removeLine = true;
                return new bool[length];
            }

            var removed = new bool[length];
            Action<int, int> mark = (start, end) =>
            {
                for (var k = start - view.ListStart; k < end - view.ListStart; k++) removed[k] = true;
            };
            var firstKept = Array.IndexOf(hidden, false);
            if (firstKept > 0)
                mark(view.Entries[0].Start, view.Entries[firstKept].Start);
            for (var i = firstKept + 1; i < hidden.Length; i++)
                if (hidden[i]) mark(view.Entries[i - 1].End, view.Entries[i].End);

            // Never leave a partially removed tappable link.
            foreach (var span in spans)
            {
                var count = 0;
                for (var k = span.Start; k < span.End; k++)
                    if (removed[k]) count++;
                if (count > 0 && count < span.End - span.Start) return null;
            }
            return removed;
        }

        private sealed class LatestPanelDescription
        {
            public string Location = "";
            public Dictionary<string, WebNode> Entities = new Dictionary<string, WebNode>(StringComparer.Ordinal);
        }

        private readonly Dictionary<string, LatestPanelDescription> _latestPanelDescriptions =
            new Dictionary<string, LatestPanelDescription>(StringComparer.OrdinalIgnoreCase);

        private void RememberPanelDescription(PlayerState p, List<RoomViewAnnotation> annotations, List<WebNode> current)
        {
            if (annotations.Count == 0) return;
            var annotation = annotations[annotations.Count - 1];
            var record = new LatestPanelDescription { Location = annotation.View.Location };
            foreach (var n in current)
            {
                if (!n.Historical && n.Source != null && annotation.Tappable.Contains(n.View.Ref))
                    record.Entities[n.View.Ref] = n;
            }
            _latestPanelDescriptions[p.Name] = record;
        }

        private void AttachPanelDescription(PlayerState p, PlayContext play, List<WebNode> nodes)
        {
            play.DescribedNpcRefs = new List<string>();
            if (!_latestPanelDescriptions.TryGetValue(p.Name, out var latest)) return;
            if (!string.Equals(latest.Location, WebLocation(p), StringComparison.Ordinal))
            {
                _latestPanelDescriptions.Remove(p.Name);
                return;
            }

            foreach (var reference in latest.Entities.Keys.ToList())
            {
                var previous = latest.Entities[reference];
                var present = nodes.Any(n => !n.Historical && n.View.Ref == reference &&
                    n.View.Type == previous.View.Type && n.Where == previous.Where &&
                    ReferenceEquals(n.Source, previous.Source));
                if (previous.Source is MonsterSpawn creature && creature.Hp <= 0) present = false;
                if (present)
                    play.DescribedNpcRefs.Add(reference);
                else
                    latest.Entities.Remove(reference);
            }
        }

        private string RememberRoomView(PlayerState player, RoomView view, string text)
        {
            lock (_state.Sync)
            {
                view.Player = player.Name;
                view.Location = WebLocation(player);
                view.Text = text;
                view.PlainLength = ColorMarkup.Strip(text).Length;
                if (!_roomViews.TryGetValue(player.Name, out var views))
                {
                    views = new Dictionary<string, RoomView>(StringComparer.Ordinal);
                    _roomViews[player.Name] = views;
                }
                views[text] = view;
                _roomViewOrder.Enqueue(view);
                while (_roomViewOrder.Count > RoomViewLimit)
                {
                    var old = _roomViewOrder.Dequeue();
                    if (_roomViews.TryGetValue(old.Player, out var oldViews) &&
                        oldViews.TryGetValue(old.Text, out var existing) && ReferenceEquals(existing, old))
                    {
                        oldViews.Remove(old.Text);
                        if (oldViews.Count == 0) _roomViews.Remove(old.Player);
                    }
                }
            }
            return text;
        }

        private List<KeyValuePair<int, RoomView>> FindRoomViews(PlayerState player, string raw)
        {
            var result = new List<KeyValuePair<int, RoomView>>();
            if (!_roomViews.TryGetValue(player.Name, out var views)) return result;
            if (views.TryGetValue(raw, out var exact))
            {
                result.Add(new KeyValuePair<int, RoomView>(0, exact));
                return result;
            }

            // Support callers that concatenate several delivered messages into one annotation call.
            if (raw.IndexOf(ColorMarkup.Start.ToString() + "title" + ColorMarkup.Mid, StringComparison.Ordinal) < 0)
                return result;
            foreach (var view in views.Values)
            {
                if (view.Text.Length >= raw.Length) continue;
                var at = raw.IndexOf(view.Text, StringComparison.Ordinal);
                while (at >= 0)
                {
                    var end = at + view.Text.Length;
                    if ((at == 0 || raw[at - 1] == '\n') &&
                        (end == raw.Length || raw[end] == '\n' || raw[end] == '\r'))
                    {
                        result.Add(new KeyValuePair<int, RoomView>(ColorMarkup.Strip(raw.Substring(0, at)).Length, view));
                    }
                    at = raw.IndexOf(view.Text, end, StringComparison.Ordinal);
                }
            }
            return result.OrderBy(x => x.Key).ToList();
        }
    }
}
