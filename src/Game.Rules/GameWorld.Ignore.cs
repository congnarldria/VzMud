using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Core
{
    public sealed partial class GameWorld
    {
        private static bool IsIgnoreCommand(string text, string verb)
        {
            return text.Equals(verb, StringComparison.OrdinalIgnoreCase) ||
                (text.Length > verb.Length && text.StartsWith(verb, StringComparison.OrdinalIgnoreCase) && char.IsWhiteSpace(text[verb.Length]));
        }

        private bool TryHandleIgnoreCommand(CommandResult result, PlayerState player, string text)
        {
            var add = IsIgnoreCommand(text, "ignore");
            var remove = IsIgnoreCommand(text, "unignore");
            if (!add && !remove) return false;

            var zh = Loc.IsChinese(Lang(player));
            var c = player.Character;
            c.IgnoredWords ??= new List<string>();
            var words = c.IgnoredWords;
            var arg = text.Substring(add ? 6 : 8).Trim();

            void Say(string en, string cn) { result.Add(player.Name, zh ? cn : en); }
            void Fail(string en, string cn) { result.Ok = false; Say(en, cn); }

            if (add && arg.Length == 0)
            {
                if (words.Count == 0)
                    Say("You are not ignoring any words. Use ignore <word or phrase>.", "你目前沒有設定遮蔽字詞。請使用 ignore <字詞或句子>。");
                else
                    Say("Ignored words (" + words.Count + "/" + IgnoreFilter.MaxWords + "):" + (char)10 + string.Join(((char)10).ToString(), words),
                        "遮蔽字詞（" + words.Count + "/" + IgnoreFilter.MaxWords + "）：" + (char)10 + string.Join(((char)10).ToString(), words));
                return true;
            }

            var normalized = string.Join(" ", arg.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();
            if (add && (normalized == "quiet on" || normalized == "quiet off"))
            {
                c.IgnoreQuiet = normalized == "quiet on";
                if (c.IgnoreQuiet)
                    Say("Filtered messages will be hidden silently.", "被過濾的訊息將直接隱藏，不顯示數量。");
                else
                    Say("A brief filtered-message counter will be shown.", "被過濾的訊息會顯示簡短的數量提示。");
                return true;
            }
            if (add && normalized == "quiet on/off") 
            {
                Fail("Use ignore quiet on or ignore quiet off.", "請使用 ignore quiet on 或 ignore quiet off。");
                return true;
            }

            if (arg == "--") arg = "";
            else if (arg.StartsWith("-- ", StringComparison.Ordinal)) arg = arg.Substring(3).Trim();
            else if (remove && arg.Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                words.Clear();
                Say("All ignored words have been cleared.", "已清除所有遮蔽字詞。");
                return true;
            }

            if (arg.Length == 0)
            {
                if (remove) Fail("Use unignore <word or phrase> or unignore all.", "請使用 unignore <字詞或句子> 或 unignore all。");
                else Fail("Enter a word or phrase to ignore.", "請輸入要遮蔽的字詞或句子。");
                return true;
            }

            var index = words.FindIndex(w => string.Equals(w, arg, StringComparison.OrdinalIgnoreCase));
            if (remove)
            {
                if (index < 0)
                {
                    Fail("Not in your ignored words: " + ColorMarkup.Strip(arg), "遮蔽清單中沒有：" + ColorMarkup.Strip(arg));
                    return true;
                }
                var removed = words[index];
                words.RemoveAt(index);
                Say("No longer ignoring: " + removed, "已移除遮蔽字詞：" + removed);
                return true;
            }

            if (arg.Any(ch => char.IsControl(ch) || ch == (char)0x2028 || ch == (char)0x2029 ||
                (ch >= (char)0xE000 && ch <= (char)0xE004)))
            {
                Fail("Ignored words cannot contain control characters.", "遮蔽字詞不能包含控制字元。");
                return true;
            }
            if (arg.Length > IgnoreFilter.MaxLength)
            {
                Fail("An ignored word or phrase can be at most " + IgnoreFilter.MaxLength + " characters.",
                    "每條遮蔽字詞最多 " + IgnoreFilter.MaxLength + " 個字元。");
                return true;
            }
            if (index >= 0)
            {
                Say("You are already ignoring: " + words[index], "已在遮蔽清單中：" + words[index]);
                return true;
            }
            if (words.Count >= IgnoreFilter.MaxWords)
            {
                Fail("You can ignore at most " + IgnoreFilter.MaxWords + " words or phrases. Remove one with unignore.",
                    "最多只能設定 " + IgnoreFilter.MaxWords + " 條遮蔽字詞。請先使用 unignore 移除。");
                return true;
            }

            words.Add(arg);
            Say("Now ignoring: " + arg, "已新增遮蔽字詞：" + arg);
            return true;
        }

        private static bool IgnoreCombatParticipant(string viewer, BattleUnit unit)
        {
            return !string.IsNullOrEmpty(unit.OwnerPlayerName) &&
                string.Equals(viewer, unit.OwnerPlayerName, StringComparison.OrdinalIgnoreCase);
        }
    }
}
