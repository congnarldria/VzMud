using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Game.Core
{
    public sealed partial class GameWorld
    {
        private sealed class WebSpan
        {
            public int Start;
            public int End;
            public string Type = "";
            public string Ref = "";
            public WebNode? Node;
        }

        private static readonly Regex WebAnsi = new Regex(@"\x1b\[[0-9;]*m", RegexOptions.Compiled);
        private static readonly Regex WebParen = new Regex(@"[\(（]([^()（）\r\n]{1,100})[\)）]", RegexOptions.Compiled);
        private static readonly Regex WebId = new Regex(@"^(.+?)(?:\s+([0-9]+))?$", RegexOptions.Compiled);
        private static readonly Regex WebAuxTail = new Regex(@"(?:\s*(?:\((?:restores[^()]*|weapon[^()]*|armor[^()]*|[^()]*HP[^()]*)\)|（[^（）]*）|<[0-9]+/[0-9]+>|\[[^\[\]]+\]|\([^()]*\)))+$", RegexOptions.Compiled);

        private static bool WebAsciiWord(char ch)
        {
            return (ch >= 'a' && ch <= 'z') || (ch >= 'A' && ch <= 'Z') || (ch >= '0' && ch <= '9') || ch == '_' || ch == '-';
        }

        private static bool WebBoundary(string s, int start, int length)
        {
            if (length <= 0) return false;
            var end = start + length;
            if (start > 0 && WebAsciiWord(s[start]) && WebAsciiWord(s[start - 1])) return false;
            if (end < s.Length && WebAsciiWord(s[end - 1]) && WebAsciiWord(s[end])) return false;
            return true;
        }

        private static bool WebFree(bool[] used, int start, int end)
        {
            if (start < 0 || end > used.Length || start >= end) return false;
            for (var i = start; i < end; i++) if (used[i]) return false;
            return true;
        }

        private static bool WebColorFits(WebNode n, string role)
        {
            switch (role)
            {
                case "item": return n.View.Type == "item";
                case "npc": return n.View.Type == "npc";
                case "monster": return n.View.Type == "monster" || n.View.Type == "corpse";
                case "container": return n.View.Type == "chest";
                case "player": return n.View.Type == "player";
                default: return true;
            }
        }

        private static int WebContextScore(WebNode n, string line, string section, string role)
        {
            var score = n.Where == "remote" ? -20 : 0;
            if (n.Historical) score -= 40;
            if (!WebColorFits(n, role)) score -= 15;
            else if (role == "item" || role == "npc" || role == "monster" || role == "container" || role == "player") score += 10;

            var l = line.ToLowerInvariant();
            if (n.View.Type == "item")
            {
                if (section == "shop") score += n.Where == "shop" ? 60 : 0;
                else if (section == "bag") score += n.Where == "bag" || n.Where == "equipped" ? 60 : 0;
                else if (l.StartsWith("on the ground") || l.StartsWith("地上")) score += n.Where == "ground" ? 60 : 0;
                else if (l.StartsWith("in the chest") || l.StartsWith("寶箱內")) score += n.Where == "chest" ? 60 : 0;
                else if (l.StartsWith("corpse") || l.Contains("corpses:")) score += n.Where == "corpse" ? 20 : 0;
                else if (n.Where != "shop") score += 5;
                // Equipped flags: an inventory lists carried items separately.
                if (section == "bag" && n.Where == "equipped") score -= 2;
            }
            return score;
        }

        public string AnnotateWebText(string name, string text, bool enabled)
        {
            lock (_state.Sync)
            {
                var raw = text ?? "";
                var ansi = ColorMarkup.ToAnsi(raw, enabled);
                var p = Find(name);
                if (p == null || string.IsNullOrEmpty(ansi)) return ansi;
                var current = CollectWebNodes(p, false);
                var all = new List<WebNode>(current);
                if (_webHistory.TryGetValue(p.Name, out var history))
                {
                    var refs = new HashSet<string>(current.Select(n => n.View.Ref));
                    foreach (var old in history)
                    {
                        if (!refs.Contains(old.View.Ref))
                        {
                            all.Add(new WebNode
                            {
                                Id = old.Id, Where = old.Where, Index = old.Index,
                                Names = old.Names, Labels = old.Labels, Historical = true, View = old.View
                            });
                        }
                    }
                }
                RememberWebNodes(p, current);

                // Record source colour roles so identical names can be distinguished by entity type.
                var roles = new List<string>();
                var roleStack = new Stack<string>();
                for (var i = 0; i < raw.Length; i++)
                {
                    if (raw[i] == ColorMarkup.Start)
                    {
                        var mid = raw.IndexOf(ColorMarkup.Mid, i + 1);
                        if (mid >= 0)
                        {
                            var role = raw.Substring(i + 1, mid - i - 1);
                            if (role == "/") { if (roleStack.Count > 0) roleStack.Pop(); }
                            else roleStack.Push(role);
                            i = mid;
                            continue;
                        }
                    }
                    var effective = "";
                    foreach (var r in roleStack)
                    {
                        if (r == "item" || r == "npc" || r == "monster" || r == "container" || r == "player" || r == "exit")
                        {
                            effective = r;
                            break;
                        }
                    }
                    roles.Add(effective);
                }
                var stripped = ColorMarkup.Strip(raw);
                var plainAll = WebAnsi.Replace(ansi, "");
                var useRoles = roles.Count == stripped.Length && stripped == plainAll;

                var output = new StringBuilder();
                var section = "";
                var plainOffset = 0;
                var roomAnnotations = (stripped == plainAll ? FindRoomViews(p, raw) : new List<KeyValuePair<int, RoomView>>())
                    .Select(v => new RoomViewAnnotation { Base = v.Key, View = v.Value }).ToList();
                var previousRemoved = false;
                var lines = ansi.Split('\n');
                for (var li = 0; li < lines.Length; li++)
                {
                    var line = lines[li].Replace("\uE000", "").Replace("\uE001", "").Replace("\uE002", "");
                    var chars = new StringBuilder();
                    var before = new List<StringBuilder> { new StringBuilder() };
                    var pos = 0;
                    foreach (Match a in WebAnsi.Matches(line))
                    {
                        for (var j = pos; j < a.Index; j++) { chars.Append(line[j]); before.Add(new StringBuilder()); }
                        before[chars.Length].Append(a.Value);
                        pos = a.Index + a.Length;
                    }
                    for (var j = pos; j < line.Length; j++) { chars.Append(line[j]); before.Add(new StringBuilder()); }
                    var plain = chars.ToString();
                    var trimmed = plain.Trim();
                    if (trimmed == "Shop:" || trimmed == "商店：" || trimmed.StartsWith("You can sell", StringComparison.OrdinalIgnoreCase))
                        section = "shop";
                    else if (trimmed == "[Inventory]" || trimmed == "【背包】")
                        section = "bag";
                    else if (trimmed.Length > 0 && !Regex.IsMatch(trimmed, @"^[0-9]+\.\s") &&
                             !(section == "shop" && (trimmed.Contains(" gold") || trimmed.Contains("金幣"))))
                        section = "";

                    var lineRoles = new string[plain.Length];
                    for (var j = 0; j < plain.Length; j++)
                        lineRoles[j] = useRoles && plainOffset + j < roles.Count ? roles[plainOffset + j] : "";
                    var spans = FindWebSpans(p, plain, all, section, lineRoles);
                    spans.Sort((a, b) => a.Start.CompareTo(b.Start));
                    bool[]? removed = null;
                    var removeLine = false;
                    foreach (var annotation in roomAnnotations)
                    {
                        var view = annotation.View;
                        foreach (var span in spans)
                        {
                            if (span.Type != "npc" || span.Node == null || span.Node.Historical ||
                                span.Node.Where != "room") continue;
                            var begin = plainOffset + span.Start - annotation.Base;
                            var finish = plainOffset + span.End - annotation.Base;
                            if (begin >= view.DescriptionStart && finish <= view.DescriptionEnd)
                                annotation.Described.Add(span.Ref);
                        }
                        var relative = plainOffset - annotation.Base;
                        if (relative >= 0 && relative < view.PlainLength)
                        {
                            foreach (var span in spans)
                            {
                                var node = span.Node;
                                if (node == null || node.Historical) continue;
                                if (span.Type == "exit" || span.Type == "wall" || span.Type == "door") continue;
                                if (current.Any(n => !n.Historical && n.View.Ref == span.Ref &&
                                    n.View.Type == span.Type && ReferenceEquals(n.Source, node.Source)))
                                    annotation.Tappable.Add(span.Ref);
                            }
                        }
                        if (plainOffset == annotation.Base + view.ListStart)
                            removed = GetRoomViewDeletions(view, plain.Length, annotation.Described, current, spans, out removeLine);
                    }

                    // Remove only the terminator of each deleted line.
                    if (li > 0 && !previousRemoved)
                    {
                        if (!(removeLine && li == lines.Length - 1))
                            output.Append((char)10);
                    }
                    previousRemoved = removeLine;

                    if (!removeLine)
                    {
                        foreach (var annotation in roomAnnotations)
                        {
                            var relative = plainOffset - annotation.Base;
                            if (relative < 0 || relative >= annotation.View.PlainLength) continue;
                            if (annotation.Id.Length == 0)
                                annotation.Id = WebRef(annotation) + "-room";
                            output.Append('\uE003').Append(annotation.Id).Append('\uE004');
                            break;
                        }
                    }

                    var starts = spans.ToDictionary(s => s.Start);
                    var ends = spans.ToDictionary(s => s.End - 1);
                    for (var j = 0; j <= plain.Length; j++)
                    {
                        output.Append(before[j]);
                        if (j == plain.Length) break;
                        if (removeLine || (removed != null && removed[j])) continue;
                        if (starts.TryGetValue(j, out var start))
                            output.Append(WebEntityMarkup.Open).Append(start.Type).Append('|').Append(start.Ref).Append(WebEntityMarkup.Sep);
                        output.Append(plain[j]);
                        if (ends.ContainsKey(j)) output.Append(WebEntityMarkup.Close);
                    }
                    plainOffset += plain.Length + (li < lines.Length - 1 ? 1 : 0);
                }
                RememberPanelDescription(p, roomAnnotations, current);
                return output.ToString();
            }
        }

        private static readonly System.Collections.Concurrent.ConcurrentDictionary<DescriptionValidator.Mention, Regex> WebNpcMentionRegex =
            new System.Collections.Concurrent.ConcurrentDictionary<DescriptionValidator.Mention, Regex>();

        private static IEnumerable<Tuple<int, int, WebNode>> MentionsForShadow(string s, List<WebNode> npcs)
        {
            var shadow = npcs.FirstOrDefault(n => n.Source is MonsterSpawn m && m.TemplateId == "shadow-figure");
            if (shadow == null) yield break;
            foreach (Match m in Regex.Matches(s, @"(?<![A-Za-z])(?:quiet alley figure|shadowy figure|alley figure)(?![A-Za-z])|暗巷中的身影|身影", RegexOptions.IgnoreCase))
                yield return Tuple.Create(m.Index, m.Index + m.Length, shadow);
        }

        private static bool IsPlaceNameMention(string s, int start, int end)
        {
            foreach (Match place in Regex.Matches(s,
                @"Warriors' Hall|Mage Tower|Ranger Lodge|Narrow Rogue Crawlspace|Bard Stage|Minstrels' Stage|Hunters' Lodge|旅人酒館|吟遊詩人舞台|戰士訓練場|戰士大廳",
                RegexOptions.IgnoreCase))
            {
                if (start < place.Index + place.Length && end > place.Index) return true;
            }
            var trimmed = s.Trim();
            return (trimmed.StartsWith("[") && trimmed.EndsWith("]")) ||
                   (trimmed.StartsWith("【") && trimmed.EndsWith("】"));
        }

        private List<WebSpan> FindWebSpans(PlayerState p, string s, List<WebNode> nodes, string section, string[] roles)
        {
            var spans = new List<WebSpan>();
            if (s.Length == 0) return spans;
            var used = new bool[s.Length];
            Func<int, int, string, string, WebNode?, bool> add = (start, end, type, reference, node) =>
            {
                if (!WebFree(used, start, end)) return false;
                for (var i = start; i < end; i++) used[i] = true;
                spans.Add(new WebSpan { Start = start, End = end, Type = type, Ref = reference, Node = node });
                return true;
            };
            Action<int, int, WebNode> addNode = (start, end, n) => add(start, end, n.View.Type, n.View.Ref, n);

            var trimmed = s.TrimStart();
            var exitLine = trimmed.StartsWith("Exits:", StringComparison.OrdinalIgnoreCase) ||
                           trimmed.StartsWith("出口：") || trimmed.StartsWith("出口:");
            if (exitLine)
            {
                var colon = s.IndexOf(':');
                var full = s.IndexOf('：');
                if (colon < 0 || (full >= 0 && full < colon)) colon = full;
                var from = colon + 1;
                var parts = Regex.Matches(s.Substring(from), @"[^,，、]+");
                foreach (Match part in parts)
                {
                    var textPart = part.Value;
                    var left = textPart.Length - textPart.TrimStart().Length;
                    var value = textPart.Trim();
                    if (value.Length == 0) continue;
                    var m = Regex.Match(value, @"^([A-Za-z]+|[\u4e00-\u9fff]{1,3})(?:\s*[\(（]([^()（）]*)[\)）])?$");
                    if (!m.Success) continue;
                    var dir = WebDirection(m.Groups[1].Value);
                    if (dir == null) continue;
                    var n = nodes.FirstOrDefault(x => x.View.Type == "exit" && !x.Historical && x.Id == dir[0]);
                    if (n != null)
                    {
                        var st = from + part.Index + left;
                        addNode(st, st + value.Length, n);
                    }
                }
            }

            // Walls and doors: highlight the specific directional phrase when present.
            var walls = nodes.Where(n => !n.Historical && (n.View.Type == "wall" || n.View.Type == "door")).ToList();
            foreach (var w in walls)
            {
                var d = WebDirection(w.Id)!;
                var word = w.View.Type == "door" ? "door" : "wall";
                var chinese = w.View.Type == "door" ? "(?:方的門|方的门|側的門|側門|方門)" : "(?:側牆壁|側牆|方的牆壁|方的牆|側石牆)";
                var rx = new Regex(@"\b(?:" + d[1] + @"|northern|southern|eastern|western)?\s*" , RegexOptions.IgnoreCase);
                string enPattern;
                if (w.Id == "n") enPattern = "(?:north|northern)";
                else if (w.Id == "s") enPattern = "(?:south|southern)";
                else if (w.Id == "e") enPattern = "(?:east|eastern)";
                else enPattern = "(?:west|western)";
                rx = new Regex(@"\b" + enPattern + @"(?:ern)?\s+" + word + @"s?\b|" + d[2] + chinese, RegexOptions.IgnoreCase);
                foreach (Match m in rx.Matches(s)) addNode(m.Index, m.Index + m.Length, w);
            }
            if (walls.Count > 0)
            {
                var facing = WebDirections[(int)p.Character.Facing][0];
                var wall = walls.FirstOrDefault(w => w.View.Type == "wall" && w.Id == facing)
                           ?? walls.FirstOrDefault(w => w.View.Type == "wall");
                if (wall != null)
                {
                    foreach (Match m in Regex.Matches(s, @"\b(?:(?:stone|brick|wooden)\s+)?walls?\b|石牆|牆壁", RegexOptions.IgnoreCase))
                        addNode(m.Index, m.Index + m.Length, wall);
                }
                var door = walls.FirstOrDefault(w => w.View.Type == "door" && w.Id == facing)
                           ?? walls.FirstOrDefault(w => w.View.Type == "door");
                if (door != null)
                {
                    foreach (Match m in Regex.Matches(s, @"\bdoors?\b", RegexOptions.IgnoreCase))
                        addNode(m.Index, m.Index + m.Length, door);
                }
            }

            var entities = nodes.Where(n => n.View.Type != "exit" && n.View.Type != "wall" && n.View.Type != "door").ToList();
            var byId = new Dictionary<string, List<WebNode>>(StringComparer.OrdinalIgnoreCase);
            foreach (var n in entities)
            {
                if (n.Id.Length == 0) continue;
                if (!byId.TryGetValue(n.Id, out var list)) { list = new List<WebNode>(); byId[n.Id] = list; }
                list.Add(n);
            }

            var occurrences = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var skippedTags = new HashSet<int>();
            WebSpan? previousSpan = null;
            string previousKey = "";

            // Prefer complete labels generated by the game, including their ids and statistics.
            if (!exitLine)
            {
                var fullLabels = new Dictionary<string, List<WebNode>>(StringComparer.OrdinalIgnoreCase);
                void Label(string label, WebNode n)
                {
                    if (string.IsNullOrWhiteSpace(label) || label.IndexOf('(') < 0) return;
                    if (!fullLabels.TryGetValue(label, out var list))
                    {
                        list = new List<WebNode>();
                        fullLabels[label] = list;
                    }
                    if (!list.Contains(n)) list.Add(n);
                }
                foreach (var n in entities)
                {
                    if (n.View.Type == "player" || n.Id.Length == 0) continue;
                    foreach (var label in n.Labels)
                    {
                        Label(label, n);
                        var token = "(" + n.Id + ")";
                        var ti = label.LastIndexOf(token, StringComparison.OrdinalIgnoreCase);
                        if (ti >= 0)
                        {
                            var indexed = label.Substring(0, ti) + "(" + n.Id + " " + n.Index + ")" + label.Substring(ti + token.Length);
                            Label(indexed, n);
                            // Exclude trailing status/enchantment tags, which are separate annotations.
                            var head = label.Substring(0, ti + token.Length);
                            Label(head, n);
                            Label(indexed.Substring(0, ti + n.Id.Length + n.Index.ToString().Length + 3), n);
                        }
                    }
                }

                var candidatesFull = new List<Tuple<int, string>>();
                foreach (var label in fullLabels.Keys)
                {
                    if (label.Length == 0) continue;
                    var at = 0;
                    while (at <= s.Length - label.Length)
                    {
                        var found = s.IndexOf(label, at, StringComparison.OrdinalIgnoreCase);
                        if (found < 0) break;
                        candidatesFull.Add(Tuple.Create(found, label));
                        at = found + Math.Max(1, label.Length);
                    }
                }
                foreach (var entry in candidatesFull.OrderBy(x => x.Item1).ThenByDescending(x => x.Item2.Length))
                {
                    var start = entry.Item1;
                    var label = entry.Item2;
                    var end = start + label.Length;
                    if (!WebFree(used, start, end) || !WebBoundary(s, start, label.Length)) continue;
                    var opts = fullLabels[label];
                    var indexedOpts = opts.Where(n =>
                        label.IndexOf("(" + n.Id + " " + n.Index + ")", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
                    if (indexedOpts.Count > 0) opts = indexedOpts;
                    var role = roles[start];
                    var ranked = opts.Select(n => new { Node = n, Score = WebContextScore(n, s, section, role) })
                        .OrderByDescending(x => x.Score).ToList();
                    var eligible = ranked.Where(x => x.Score == ranked[0].Score).Select(x => x.Node).ToList();
                    var key = "full|" + eligible[0].View.Type + "|" + eligible[0].Where + "|" + eligible[0].Id;
                    var consecutive = false;
                    if (previousSpan != null && previousKey == key && previousSpan.End <= start)
                    {
                        var between = Regex.Replace(s.Substring(previousSpan.End, start - previousSpan.End),
                            @"\([^()]*\)|\[[^\[\]]*\]|<[^<>]*>", "");
                        consecutive = Regex.IsMatch(between, @"^[\s,，、;]*$");
                    }
                    var occurrence = consecutive && occurrences.ContainsKey(key) ? occurrences[key] + 1 : 0;
                    occurrences[key] = occurrence;
                    var chosen = eligible[Math.Min(occurrence, eligible.Count - 1)];
                    addNode(start, end, chosen);
                    previousSpan = spans[spans.Count - 1];
                    previousKey = key;
                }
                foreach (var key in occurrences.Keys.ToList())
                {
                    if (key.StartsWith("full|", StringComparison.Ordinal))
                        occurrences[key.Substring(5)] = occurrences[key];
                }
                if (previousKey.StartsWith("full|", StringComparison.Ordinal))
                    previousKey = previousKey.Substring(5);
            }

            foreach (Match paren in WebParen.Matches(s))
            {
                if (!WebFree(used, paren.Index, paren.Index + paren.Length)) continue;
                var content = paren.Groups[1].Value.Trim();
                string id = content;
                var explicitIndex = 0;
                if (!byId.ContainsKey(id))
                {
                    var im = Regex.Match(content, @"^(.+?)\s+([0-9]+)$");
                    if (im.Success)
                    {
                        id = im.Groups[1].Value.Trim();
                        int.TryParse(im.Groups[2].Value, out explicitIndex);
                    }
                }

                var beforeTag = paren.Index;
                while (beforeTag > 0 && s[beforeTag - 1] == ' ') beforeTag--;
                if (beforeTag > 0 && (s[beforeTag - 1] == ')' || s[beforeTag - 1] == '）') && used[beforeTag - 1])
                {
                    // Status and modifier tags following an entity label are not separate entities.
                    skippedTags.Add(paren.Index + paren.Length - 1);
                    continue;
                }
                if (beforeTag > 0 && (s[beforeTag - 1] == ')' || s[beforeTag - 1] == '）') &&
                    skippedTags.Contains(beforeTag - 1))
                {
                    skippedTags.Add(paren.Index + paren.Length - 1);
                    continue;
                }

                var end = paren.Index + paren.Length;
                var nameEnd = paren.Index;
                while (nameEnd > 0 && s[nameEnd - 1] == ' ') nameEnd--;
                var role = roles[paren.Index];

                List<WebNode>? candidates = null;
                byId.TryGetValue(id, out candidates);
                candidates = candidates ?? new List<WebNode>();

                // Find the beginning of the displayed name. Look for known names before the id,
                // skipping stat, socket and modifier annotations inserted between name and id.
                var bestStart = -1;
                WebNode? named = null;
                var namedStarts = new List<Tuple<WebNode, int>>();
                var positions = new List<int> { nameEnd };
                for (var k = 0; k < 6; k++)
                {
                    var at = positions[positions.Count - 1];
                    if (at <= 0) break;
                    var last = s[at - 1];
                    char open = last == ')' ? '(' : last == '）' ? '（' : last == ']' ? '[' : last == '>' ? '<' : '\0';
                    if (open == '\0') break;
                    var oi = s.LastIndexOf(open, at - 1);
                    if (oi < 0 || !WebFree(used, oi, at)) break;
                    oi--; 
                    while (oi >= 0 && s[oi] == ' ') oi--;
                    positions.Add(oi + 1);
                }

                foreach (var at in positions)
                {
                    foreach (var n in candidates)
                    {
                        foreach (var nm in n.Names)
                        {
                            var st = at - nm.Length;
                            if (st < 0 || !WebFree(used, st, end)) continue;
                            if (string.Compare(s, st, nm, 0, nm.Length, StringComparison.OrdinalIgnoreCase) != 0) continue;
                            if (!WebBoundary(s, st, nm.Length)) continue;
                            namedStarts.Add(Tuple.Create(n, st));
                        }
                    }
                    if (namedStarts.Count > 0) break;
                }

                if (namedStarts.Count > 0)
                {
                    bestStart = namedStarts.Min(x => x.Item2);
                    // Include Chinese name followed by its English translation, even for a modified name.
                    var beforeName = bestStart;
                    if (s[beforeName] == '(') { }
                    if (bestStart > 0 && bestStart < end && paren.Index > bestStart)
                    {
                        // The longest matching suffix is preferred below through namedStarts.
                    }
                    named = namedStarts.OrderBy(x => x.Item2).First().Item1;
                    candidates = namedStarts.Select(x => x.Item1).Distinct().ToList();
                }

                // Color markup delimits the whole label, including names not known in advance.
                if (role.Length > 0)
                {
                    var cs = paren.Index;
                    while (cs > 0 && roles[cs - 1] == role && !used[cs - 1]) cs--;
                    while (cs < paren.Index && s[cs] == ' ') cs++;
                    if (cs < nameEnd && (bestStart < 0 || cs < bestStart))
                    {
                        var colored = s.Substring(cs, paren.Index - cs);
                        // NPC speech is coloured as a whole line; don't consume the preceding sentence.
                        var speech = colored.Contains(": ") || colored.Contains("：") || colored.Contains(", ");
                        if (!speech && (candidates.Count > 0 || role == "item" || role == "monster" || role == "npc" || role == "container"))
                        {
                            // A single colour span may contain several entities only rarely.
                            if (!Regex.IsMatch(colored, @"\([A-Za-z0-9_-]+(?: [0-9]+)?\)\s+[A-Z]"))
                                bestStart = Math.Min(bestStart < 0 ? cs : bestStart, cs);
                        }
                    }
                }

                if (candidates.Count == 0)
                {
                    // Keep previously unknown catalog references tappable, without actions.
                    if (exitLine || !Regex.IsMatch(id, @"^[a-z][a-z0-9_+-]*$")) continue;
                    var template = Content.Templates.FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));
                    var item = Content.Items.FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));
                    var type = role == "item" ? "item" : role == "npc" ? "npc" : role == "monster" ? "monster" :
                               role == "container" ? "chest" : role == "player" ? "player" :
                               item != null ? "item" : template != null ? (template.Kind == "npc" ? "npc" : "monster") : "";
                    var knownNames = new List<string>();
                    if (template != null) { AddWebName(knownNames, template.Name); AddWebName(knownNames, template.Zh); AddWebName(knownNames, Loc.MonsterName("en", id)); AddWebName(knownNames, Loc.MonsterName("zh-TW", id)); }
                    if (item != null) { AddWebName(knownNames, item.Name); AddWebName(knownNames, item.Zh); }
                    foreach (var at in positions)
                    {
                        foreach (var nm in knownNames.OrderByDescending(x => x.Length))
                        {
                            var st = at - nm.Length;
                            if (st >= 0 && WebFree(used, st, end) &&
                                string.Compare(s, st, nm, 0, nm.Length, StringComparison.OrdinalIgnoreCase) == 0 &&
                                WebBoundary(s, st, nm.Length))
                            {
                                if (bestStart < 0 || st < bestStart) bestStart = st;
                            }
                        }
                        if (bestStart >= 0) break;
                    }
                    if (type.Length > 0 && bestStart >= 0 && bestStart < nameEnd)
                    {
                        add(bestStart, end, type, "missing:" + type + ":" + id, null);
                    }
                    continue;
                }

                // North (tavern) and similar exit destinations are not entities.
                if (exitLine) continue;

                if (bestStart < 0)
                {
                    // English entity names can be inferred from the capitalized phrase immediately before (id).
                    var prefix = s.Substring(0, nameEnd);
                    var inferred = Regex.Match(prefix, @"(?:[A-Z][A-Za-z'’+-]*|[A-Z][A-Za-z'’+-]*)(?:\s+(?:of|the|[A-Z][A-Za-z'’+-]*))*$");
                    var generic = candidates.Any(n => n.View.Type == "item" || n.View.Type == "monster" || n.View.Type == "npc" || n.View.Type == "chest" || n.View.Type == "corpse");
                    if (!generic) continue;

                    // If an intervening annotation was present, infer before that annotation.
                    foreach (var at in positions)
                    {
                        prefix = s.Substring(0, at);
                        inferred = Regex.Match(prefix, @"[A-Z][A-Za-z'’+-]*(?:\s+(?:of|the|[A-Z][A-Za-z'’+-]*))*$");
                        if (inferred.Success && inferred.Index < at && WebFree(used, inferred.Index, end))
                        {
                            var st = inferred.Index;
                            bestStart = st;
                            break;
                        }
                        var cjk = Regex.Match(prefix, @"[\u4e00-\u9fff]{2,12}$");
                        if (cjk.Success && at > 0 && WebFree(used, cjk.Index, end))
                        {
                            var value = cjk.Value;
                            var matchId = candidates.SelectMany(n => n.Names).Where(x => value.EndsWith(x, StringComparison.OrdinalIgnoreCase))
                                .OrderByDescending(x => x.Length).FirstOrDefault();
                            if (matchId != null)
                            {
                                bestStart = at - matchId.Length;
                                break;
                            }
                        }
                    }
                    if (bestStart < 0)
                    {
                        // Lower-case item names are also displayed directly before their id by some events.
                        var direct = Regex.Match(s.Substring(0, nameEnd), @"[a-z][a-z'-]*$");
                        if (direct.Success && nameEnd == paren.Index)
                            bestStart = direct.Index;
                    }
                    if (bestStart < 0) continue;
                }

                // Prefer entities whose entire displayed name matches.
                var scored = candidates.Select(n =>
                {
                    var score = WebContextScore(n, s, section, role);
                    var ms = namedStarts.Where(x => ReferenceEquals(x.Item1, n)).ToList();
                    if (ms.Count > 0) score += 30 + (bestStart == ms.Min(x => x.Item2) ? 5 : 0);
                    var shown = s.Substring(bestStart, paren.Index - bestStart);
                    if (n.View.Type == "corpse") score += shown.IndexOf("corpse", StringComparison.OrdinalIgnoreCase) >= 0 || shown.Contains("屍體") ? 40 : -40;
                    return new { Node = n, Score = score };
                }).ToList();

                var top = scored.Max(x => x.Score);
                var chosen = scored[0].Node;
                var eligible = scored.Where(x => x.Score == top).Select(x => x.Node).ToList();
                // Equivalent duplicate entities have equal scores.
                if (explicitIndex > 0)
                {
                    var exactIndex = eligible.FirstOrDefault(n => n.Index == explicitIndex)
                        ?? candidates.FirstOrDefault(n => !n.Historical && n.Index == explicitIndex);
                    chosen = exactIndex ?? eligible[0];
                }
                else
                {
                    var key = eligible[0].View.Type + "|" + eligible[0].Where + "|" + id;
                    var list = previousSpan != null && string.Equals(previousKey, key, StringComparison.OrdinalIgnoreCase);
                    if (list)
                    {
                        var between = s.Substring(previousSpan!.End, Math.Max(0, bestStart - previousSpan.End));
                        between = Regex.Replace(between, @"\([^()]*\)|\[[^\[\]]*\]|<[^<>]*>", "");
                        list = Regex.IsMatch(between, @"^[\s,，、;]*$") || string.Equals(between.Trim(), "and", StringComparison.OrdinalIgnoreCase);
                    }
                    var occurrence = list && occurrences.ContainsKey(key) ? occurrences[key] + 1 : 0;
                    occurrences[key] = occurrence;
                    chosen = eligible[Math.Min(occurrence, eligible.Count - 1)];
                    previousKey = key;
                }
                if (explicitIndex > 0) previousKey = "";

                if (add(bestStart, end, chosen.View.Type, chosen.View.Ref, chosen))
                    previousSpan = spans[spans.Count - 1];
                else
                    previousSpan = null;
                if (named == null && bestStart < 0) previousSpan = null;
            }

            // Bare names in NPC speech, combat events, player lists and room descriptions.
            var names = new List<Tuple<string, WebNode>>();
            foreach (var n in entities)
            {
                foreach (var nm in n.Names)
                {
                    var cjk = nm.Any(ch => ch >= '\u4e00' && ch <= '\u9fff');
                    if (nm.Length < (cjk ? 2 : 3)) continue;
                    if (n.Historical && n.View.Type == "player") continue;
                    names.Add(Tuple.Create(nm, n));
                }
            }

            // Build one regex is unnecessary: scan each distinct name, longest first.
            foreach (var group in names.GroupBy(x => x.Item1, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Key.Length))
            {
                var nm = group.Key;
                var at = 0;
                var bareCount = new Dictionary<string, int>();
                while (at <= s.Length - nm.Length)
                {
                    var found = s.IndexOf(nm, at, StringComparison.OrdinalIgnoreCase);
                    if (found < 0) break;
                    at = found + 1;
                    var end = found + nm.Length;
                    if (!WebFree(used, found, end) || !WebBoundary(s, found, nm.Length)) continue;

                    // Do not link a name that is actually part of a different parenthesized label,
                    // such as a skill name sharing a creature's name.
                    var after = end;
                    while (after < s.Length && s[after] == ' ') after++;
                    if (after < s.Length && s[after] == '(')
                    {
                        var close = s.IndexOf(')', after + 1);
                        if (close > after)
                        {
                            var nextId = s.Substring(after + 1, close - after - 1);
                            if (Regex.IsMatch(nextId, @"^[a-z][a-z0-9_-]*(?: [0-9]+)?$")) continue;
                        }
                    }

                    var role = roles[found];
                    if (role == "exit") continue;
                    var opts = group.Select(g => g.Item2).Distinct()
                        .Select(n => new { Node = n, Score = WebContextScore(n, s, section, role) })
                        .OrderByDescending(x => x.Score).ToList();
                    if (opts.Count == 0) continue;
                    var best = opts[0];
                    if (best.Node.Historical) continue;
                    if (best.Node.Where == "remote")
                    {
                        // Remote players are still identifiable in tells, global messages and who lists.
                        if (!string.Equals(s.Substring(found, nm.Length), best.Node.Id, StringComparison.OrdinalIgnoreCase)) continue;
                    }
                    // Avoid turning ordinary lower-case prose into item links for shop goods.
                    if (best.Node.Where == "shop" && section != "shop") continue;

                    var equal = opts.Where(x => x.Score == best.Score && x.Node.Where == best.Node.Where).ToList();
                    bareCount.TryGetValue(nm, out var count);
                    // Comma-separated lists of players enumerate each player already by distinct names.
                    var selected = best.Node;
                    if (equal.Count > 1 && count > 0 && found >= 2)
                    {
                        var sep = s.Substring(Math.Max(0, found - 2), Math.Min(2, found));
                        if (sep.Contains(",") || sep.Contains("、"))
                            selected = equal[Math.Min(count, equal.Count - 1)].Node;
                    }
                    bareCount[nm] = count + 1;
                    addNode(found, end, selected);
                    at = end;
                }
            }

            // Descriptions often name present NPCs by role, alias or plural form.
            if (!exitLine)
            {
                var npcs = entities.Where(n => !n.Historical && n.View.Type == "npc" && n.Where == "room").ToList();
                if (npcs.Count > 0)
                {
                    var mentions = new List<Tuple<int, int, WebNode>>();
                    NpcTemplate? TemplateOf(WebNode n)
                    {
                        var id = n.Source is MonsterSpawn m ? m.TemplateId :
                                 n.Unit != null ? n.Unit.TemplateId : n.Id;
                        return Content.FindTemplate(id);
                    }

                    foreach (var mention in DescriptionValidator.WebNpcMentions())
                    {
                        var eligible = npcs.Where(n =>
                        {
                            var t = TemplateOf(n);
                            return t != null && DescriptionValidator.Matches(mention, new[] { t });
                        }).ToList();
                        if (eligible.Count == 0) continue;

                        var preferred = eligible.FirstOrDefault(n =>
                        {
                            var t = TemplateOf(n);
                            return t != null && mention.Entities.Any(e => string.Equals(e, t.Id, StringComparison.OrdinalIgnoreCase));
                        }) ?? eligible[0];

                        if (!WebNpcMentionRegex.TryGetValue(mention, out var regex))
                        {
                            var pattern = @"(?<![A-Za-z0-9_-])(?:" + mention.En + @")(?![A-Za-z0-9_-])";
                            if (mention.Zh.Length > 0) pattern += "|" + string.Join("|", mention.Zh);
                            regex = new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.Compiled);
                            WebNpcMentionRegex[mention] = regex;
                        }
                        foreach (Match m in regex.Matches(s))
                        {
                            if (m.Length == 0) continue;
                            var start = m.Index;
                            var end = m.Index + m.Length;
                            var chosen = preferred;

                            // Combine a profession with the following word "trainer" and choose that trainer.
                            if (m.Value.StartsWith("trainer", StringComparison.OrdinalIgnoreCase))
                            {
                                var prefix = Regex.Match(s.Substring(0, start),
                                    @"(?<![A-Za-z])(warrior|mage|rogue|cleric|priest|ranger|bard)\s+$", RegexOptions.IgnoreCase);
                                if (prefix.Success)
                                {
                                    var profession = prefix.Groups[1].Value.ToLowerInvariant();
                                    if (profession == "priest") profession = "cleric";
                                    var specific = eligible.FirstOrDefault(n =>
                                        string.Equals(TemplateOf(n)?.ClassId, profession, StringComparison.OrdinalIgnoreCase));
                                    if (specific != null)
                                    {
                                        chosen = specific;
                                        start = prefix.Index;
                                    }
                                }
                            }
                            else if (m.Value == "導師")
                            {
                                var professions = new Dictionary<string, string>
                                {
                                    { "戰士", "warrior" }, { "法師", "mage" }, { "盜賊", "rogue" },
                                    { "牧師", "cleric" }, { "遊俠", "ranger" }, { "吟遊詩人", "bard" }
                                };
                                foreach (var profession in professions)
                                {
                                    if (start >= profession.Key.Length &&
                                        string.CompareOrdinal(s, start - profession.Key.Length, profession.Key, 0, profession.Key.Length) == 0)
                                    {
                                        var specific = eligible.FirstOrDefault(n =>
                                            string.Equals(TemplateOf(n)?.ClassId, profession.Value, StringComparison.OrdinalIgnoreCase));
                                        if (specific != null)
                                        {
                                            chosen = specific;
                                            start -= profession.Key.Length;
                                            break;
                                        }
                                    }
                                }
                            }
                            mentions.Add(Tuple.Create(start, end, chosen));
                        }
                    }

                    foreach (var match in MentionsForShadow(s, npcs)) mentions.Add(match);

                    foreach (var m in mentions.OrderByDescending(x => x.Item2 - x.Item1).ThenBy(x => x.Item1))
                    {
                        var start = m.Item1;
                        var end = m.Item2;
                        if (!WebFree(used, start, end)) continue;
                        var role = roles[start];
                        if (role.Length > 0 && role != "npc") continue;

                        // Place names are not creatures.
                        if (IsPlaceNameMention(s, start, end)) continue;

                        // Do not reinterpret a parenthesized id or status tag.
                        var open = Math.Max(s.LastIndexOf('(', start), s.LastIndexOf('（', start));
                        var close = Math.Max(s.LastIndexOf(')', start), s.LastIndexOf('）', start));
                        if (open > close) continue;

                        // A name immediately followed by another entity's id belongs to that label.
                        var after = end;
                        while (after < s.Length && s[after] == ' ') after++;
                        if (after < s.Length && s[after] == '(')
                        {
                            var endParen = s.IndexOf(')', after + 1);
                            if (endParen > after &&
                                Regex.IsMatch(s.Substring(after + 1, endParen - after - 1), @"^[a-z][a-z0-9_-]*(?: [0-9]+)?$"))
                                continue;
                        }
                        addNode(start, end, m.Item3);
                    }
                }
            }

            // Directional exits mentioned in prose, only as explicit directional phrases.
            foreach (var n in nodes.Where(n => n.View.Type == "exit" && !n.Historical))
            {
                var d = WebDirection(n.Id);
                if (d == null || n.Id == "u" || n.Id == "d") continue;
                foreach (Match m in Regex.Matches(s, @"\b" + d[1] + @"\b", RegexOptions.IgnoreCase))
                {
                    var before = s.Substring(Math.Max(0, m.Index - 16), Math.Min(16, m.Index)).ToLowerInvariant();
                    var afterStart = m.Index + m.Length;
                    var after = s.Substring(afterStart, Math.Min(12, s.Length - afterStart)).ToLowerInvariant();
                    if (Regex.IsMatch(before, @"(?:\bto the|\bfrom the|\bgo|\bmove|\bmoving|\bstep|\bback into the|\bhead|\btoward|\btowards|\bfacing|\bexit|\bexits?:?\s.*)$") ||
                        Regex.IsMatch(after, @"^\s+(?:exit|passage|path|arch|way|back)\b"))
                    {
                        // "To the east rises..." is a sensible exit reference.
                        addNode(m.Index, m.Index + m.Length, n);
                    }
                }
                foreach (Match m in Regex.Matches(s, @"(?:往|向|朝|面向)" + d[2] + @"(?![北南東西])|" + d[2] + @"(?:方出口|方通道|方)"))
                {
                    var offset = 0;
                    var length = m.Length;
                    if (m.Value[0] == '往' || m.Value[0] == '向' || m.Value[0] == '朝') { offset = 1; length--; }
                    else if (m.Value.StartsWith("面向")) { offset = 2; length -= 2; }
                    addNode(m.Index + offset, m.Index + offset + length, n);
                }
            }
            return spans;
        }
    }
}
