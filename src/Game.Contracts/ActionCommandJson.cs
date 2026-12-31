using System;

namespace Game.Core
{
    /// <summary>Turns a model JSON reply into an ActionCommand. Only whitelist fields are read.</summary>
    public static class ActionCommandJson
    {
        public static ActionCommand ParseLoose(string? text)
        {
            var cmd = new ActionCommand { Type = ActionType.Unknown, Raw = text ?? "" };
            if (string.IsNullOrWhiteSpace(text))
            {
                return cmd;
            }

            var json = ExtractObject(text);
            var type = ReadString(json, "type") ?? ReadString(json, "action") ?? "";
            var argument = ReadString(json, "target") ?? ReadString(json, "argument") ?? "";
            var mapped = CommandParser.Parse(string.IsNullOrEmpty(argument) ? type : type + " " + argument);
            if (mapped.Type != ActionType.Unknown)
            {
                return mapped;
            }

            return CommandParser.Parse(type);
        }

        private static string ExtractObject(string text)
        {
            var start = text.IndexOf('{');
            var end = text.LastIndexOf('}');
            if (start >= 0 && end > start)
            {
                return text.Substring(start, end - start + 1);
            }

            return text;
        }

        private static string? ReadString(string json, string key)
        {
            var needle = "\"" + key + "\"";
            var i = json.IndexOf(needle, StringComparison.OrdinalIgnoreCase);
            if (i < 0)
            {
                return null;
            }

            var colon = json.IndexOf(':', i + needle.Length);
            if (colon < 0)
            {
                return null;
            }

            var q1 = json.IndexOf('"', colon + 1);
            if (q1 < 0)
            {
                return null;
            }

            var q2 = json.IndexOf('"', q1 + 1);
            if (q2 < 0)
            {
                return null;
            }

            return json.Substring(q1 + 1, q2 - q1 - 1);
        }
    }
}
