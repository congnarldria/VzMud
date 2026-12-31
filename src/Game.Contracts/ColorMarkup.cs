using System;
using System.Collections.Generic;
using System.Text;

namespace Game.Core
{
    /// <summary>Hot-reloadable ANSI colour scheme. Codes are SGR numbers such as 31 or 1.</summary>
    public sealed class ColorScheme
    {
        public Dictionary<string, string> Codes { get; set; } =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public static ColorScheme CreateDefault()
        {
            var scheme = new ColorScheme();
            scheme.Codes["monster"] = "31";
            scheme.Codes["npc"] = "33";
            scheme.Codes["item"] = "32";
            scheme.Codes["container"] = "32";
            scheme.Codes["dim"] = "2";
            scheme.Codes["negative"] = "91";
            scheme.Codes["positive"] = "92";
            scheme.Codes["anomaly"] = "95";
            scheme.Codes["quirky"] = "1;36";
            scheme.Codes["anomalySkill"] = "93";
            scheme.Codes["rarity"] = "96";
            scheme.Codes["player"] = "97";
            scheme.Codes["exit"] = "1;94";
            scheme.Codes["title"] = "1";
            scheme.Codes["system"] = "96";
            scheme.Codes["error"] = "91";
            scheme.Codes["bridge"] = "95";
            scheme.Codes["map.wall"] = "90";
            scheme.Codes["map.door"] = "33";
            scheme.Codes["map.self"] = "1;97";
            scheme.Codes["map.player"] = "95";
            scheme.Codes["map.monster"] = "91";
            scheme.Codes["map.npc"] = "96";
            scheme.Codes["map.chest"] = "92";
            scheme.Codes["map.stairs"] = "94";
            scheme.Codes["map.trap"] = "1;91";
            scheme.Codes["map.effect"] = "93";
            scheme.Codes["map.magic"] = "95";
            scheme.Codes["status.afk"] = "2;90";
            scheme.Codes["map.rift"] = "1;95";
            scheme.Codes["reset"] = "0";
            return scheme;
        }

        public string Code(string kind)
        {
            string value;
            if (Codes != null && Codes.TryGetValue(kind, out value) && !string.IsNullOrWhiteSpace(value))
            {
                return value.Trim();
            }

            string fallback;
            if (CreateDefault().Codes.TryGetValue(kind, out fallback))
            {
                return fallback;
            }

            return "0";
        }
    }

    /// <summary>Embeds colour roles in telnet text. JSON output strips the markers.</summary>
    public static class ColorMarkup
    {
        public const char Start = '\u001e';
        public const char Mid = '\u001f';

        private static readonly object Sync = new object();
        private static ColorScheme _current = ColorScheme.CreateDefault();

        public static ColorScheme Current
        {
            get
            {
                lock (Sync)
                {
                    return _current;
                }
            }
        }

        public static void SetScheme(ColorScheme? scheme)
        {
            lock (Sync)
            {
                _current = scheme ?? ColorScheme.CreateDefault();
                if (_current.Codes == null || _current.Codes.Count == 0)
                {
                    _current = ColorScheme.CreateDefault();
                }
            }
        }

        public static string Wrap(string kind, string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return text ?? "";
            }

            return Start + kind + Mid + text + Start + "/" + Mid;
        }

        public static string Strip(string? text)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf(Start) < 0)
            {
                return text ?? "";
            }

            var sb = new StringBuilder(text.Length);
            for (var i = 0; i < text.Length; i++)
            {
                if (text[i] != Start)
                {
                    sb.Append(text[i]);
                    continue;
                }

                var mid = text.IndexOf(Mid, i + 1);
                if (mid < 0)
                {
                    sb.Append(text[i]);
                    continue;
                }

                i = mid;
            }

            return sb.ToString();
        }

        public static string ToAnsi(string? text, bool enabled)
        {
            var raw = text ?? "";
            if (!enabled)
            {
                return Strip(raw);
            }

            if (raw.IndexOf(Start) < 0)
            {
                return raw;
            }

            var scheme = Current;
            var sb = new StringBuilder(raw.Length + 16);
            var stack = new Stack<string>();
            for (var i = 0; i < raw.Length; i++)
            {
                if (raw[i] != Start)
                {
                    sb.Append(raw[i]);
                    continue;
                }

                var mid = raw.IndexOf(Mid, i + 1);
                if (mid < 0)
                {
                    sb.Append(raw[i]);
                    continue;
                }

                var kind = raw.Substring(i + 1, mid - i - 1);
                if (kind == "/")
                {
                    if (stack.Count > 0)
                    {
                        stack.Pop();
                    }

                    sb.Append("\u001b[").Append(scheme.Code("reset")).Append('m');
                    if (stack.Count > 0)
                    {
                        sb.Append("\u001b[").Append(scheme.Code(stack.Peek())).Append('m');
                    }
                }
                else
                {
                    stack.Push(kind);
                    sb.Append("\u001b[").Append(scheme.Code(kind)).Append('m');
                }

                i = mid;
            }

            sb.Append("\u001b[").Append(scheme.Code("reset")).Append('m');
            return sb.ToString();
        }
    }
}
