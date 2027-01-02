using System;
using System.Collections.Generic;
using System.Text;

namespace Game.Core
{
    public static class IgnoreFilter
    {
        public const int MaxWords = 50;
        public const int MaxLength = 80;

        public static string Visible(string? text)
        {
            var plain = ColorMarkup.Strip(text ?? "");
            if (plain.IndexOf((char)27) < 0 && plain.IndexOf(WebEntityMarkup.Open) < 0) return plain;
            var sb = new StringBuilder(plain.Length);
            for (var i = 0; i < plain.Length; i++)
            {
                var ch = plain[i];
                if (ch == (char)27 && i + 1 < plain.Length && plain[i + 1] == '[')
                {
                    i += 2;
                    while (i < plain.Length && !(plain[i] >= '@' && plain[i] <= '~')) i++;
                    continue;
                }
                if (ch == WebEntityMarkup.Open)
                {
                    var sep = plain.IndexOf(WebEntityMarkup.Sep, i + 1);
                    if (sep >= 0) { i = sep; continue; }
                }
                if (ch == WebEntityMarkup.Close) continue;
                sb.Append(ch);
            }
            return sb.ToString();
        }

        public static bool Matches(IEnumerable<string>? words, string? text)
        {
            if (words == null || string.IsNullOrEmpty(text)) return false;
            string? visible = null;
            foreach (var word in words)
            {
                if (string.IsNullOrWhiteSpace(word)) continue;
                visible ??= Visible(text);
                if (visible.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
        }

        /// <summary>Returns true when the entire received message should be dropped.</summary>
        public static bool ShouldDrop(Character recipient, string sender, string text, bool isTell, bool senderIsAdmin)
        {
            if (string.Equals(recipient.Name, sender, StringComparison.OrdinalIgnoreCase)) return false;
            if (isTell && senderIsAdmin) return false;
            return Matches(recipient.IgnoredWords, text);
        }

        public static bool ShouldDrop(Character recipient, GameMessage message, bool senderIsAdmin)
        {
            // Unmarked messages are protected: own command results, system notices,
            // warnings, deaths, and the recipient's own combat.
            if (!message.Filterable) return false;
            return ShouldDrop(recipient, message.Sender, message.Text, message.IsTell, senderIsAdmin);
        }

        public static string Help(string? lang)
        {
            if (Loc.IsChinese(lang))
                return "ignore 列出遮蔽字詞。ignore <字詞或句子> 新增。unignore <字詞或句子> 移除。unignore all 全部清除。" +
                    "其他玩家或生物傳來的訊息只要包含遮蔽字詞（不分大小寫），整則訊息都會被隱藏。最多 " + MaxWords +
                    " 條，每條最多 " + MaxLength + " 個字元，並隨角色儲存。" +
                    "ignore quiet on|off 隱藏或顯示被過濾訊息的數量。" +
                    "系統與管理員公告、自己的指令結果與戰鬥、死亡或危險警告，以及管理員的密語，永遠不會被過濾。" +
                    "若要新增保留字詞，可使用 ignore -- quiet on；移除 all 這個字詞可使用 unignore -- all。";
            return "ignore lists ignored words. ignore <word or phrase> adds one. unignore <word or phrase> removes one. unignore all clears the list. " +
                "If a message from another player or entity contains an ignored word (case-insensitive), the entire message is hidden. " +
                "Up to " + MaxWords + " entries of " + MaxLength + " characters each are saved with your character. " +
                "ignore quiet on|off hides or shows the filtered-message counter. " +
                "System and admin notices, your own command responses and combat, death and danger warnings, and tells from admins are never filtered. " +
                "Use ignore -- quiet on to add a reserved phrase, or unignore -- all to remove only the word all.";
        }
    }
}
