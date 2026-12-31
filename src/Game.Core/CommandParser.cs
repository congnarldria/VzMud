using System;
using System.Collections.Generic;
using System.Text;

namespace Game.Core
{
    /// <summary>
    /// 將 telnet / JSON 文字指令解析成 ActionCommand。
    /// 支援繁體中文與英文別名；中文動詞可與受詞黏在一起（例如「攻擊哥布林」）。
    /// </summary>
    public static class CommandParser
    {
        private static readonly Dictionary<string, ActionType> Exact =
            new Dictionary<string, ActionType>(StringComparer.OrdinalIgnoreCase)
            {
                ["look"] = ActionType.Look, ["l"] = ActionType.Look, ["看"] = ActionType.Look, ["查看"] = ActionType.Look, ["觀察"] = ActionType.Look,
                ["help"] = ActionType.Help, ["?"] = ActionType.Help, ["說明"] = ActionType.Help, ["幫助"] = ActionType.Help, ["指令"] = ActionType.Help,
                ["status"] = ActionType.Status, ["st"] = ActionType.Status, ["狀態"] = ActionType.Status, ["属性"] = ActionType.Status, ["屬性"] = ActionType.Status,
                ["inventory"] = ActionType.Inventory, ["inv"] = ActionType.Inventory, ["i"] = ActionType.Inventory, ["背包"] = ActionType.Inventory, ["物品"] = ActionType.Inventory,
                ["who"] = ActionType.Who, ["在線"] = ActionType.Who, ["線上"] = ActionType.Who, ["誰"] = ActionType.Who,
                ["map"] = ActionType.Map, ["地圖"] = ActionType.Map, ["小地圖"] = ActionType.Map,
                ["quit"] = ActionType.Quit, ["exit"] = ActionType.Quit, ["離開遊戲"] = ActionType.Quit, ["離線"] = ActionType.Quit,
                ["forward"] = ActionType.Forward, ["fwd"] = ActionType.Forward, ["前進"] = ActionType.Forward, ["前"] = ActionType.Forward,
                ["back"] = ActionType.Back, ["backward"] = ActionType.Back, ["後退"] = ActionType.Back, ["後"] = ActionType.Back,
                ["left"] = ActionType.TurnLeft, ["turnleft"] = ActionType.TurnLeft, ["左轉"] = ActionType.TurnLeft, ["左"] = ActionType.TurnLeft,
                ["right"] = ActionType.TurnRight, ["turnright"] = ActionType.TurnRight, ["右轉"] = ActionType.TurnRight, ["右"] = ActionType.TurnRight,
                ["enter"] = ActionType.EnterDungeon, ["dungeon"] = ActionType.EnterDungeon, ["進入地城"] = ActionType.EnterDungeon, ["進地城"] = ActionType.EnterDungeon, ["地城"] = ActionType.EnterDungeon,
                ["leave"] = ActionType.LeaveDungeon, ["town"] = ActionType.LeaveDungeon, ["回城"] = ActionType.LeaveDungeon, ["離開地城"] = ActionType.LeaveDungeon, ["出城"] = ActionType.LeaveDungeon,
                ["open"] = ActionType.OpenChest, ["打開"] = ActionType.OpenChest, ["開箱"] = ActionType.OpenChest, ["開"] = ActionType.OpenChest,
                ["pickup"] = ActionType.Pickup, ["get"] = ActionType.Pickup, ["take"] = ActionType.Pickup, ["撿起"] = ActionType.Pickup, ["拾取"] = ActionType.Pickup, ["撿"] = ActionType.Pickup,
                ["rest"] = ActionType.Rest, ["休息"] = ActionType.Rest, ["睡"] = ActionType.Rest,
                ["buy"] = ActionType.BuyPotion, ["購買"] = ActionType.BuyPotion, ["買藥水"] = ActionType.BuyPotion, ["購買藥水"] = ActionType.BuyPotion,
                ["accept"] = ActionType.PartyAccept, ["接受"] = ActionType.PartyAccept, ["同意"] = ActionType.PartyAccept,
                ["decline"] = ActionType.PartyDecline, ["拒絕"] = ActionType.PartyDecline,
                ["party"] = ActionType.PartyStatus, ["隊伍"] = ActionType.PartyStatus, ["組隊"] = ActionType.PartyStatus,
                ["disband"] = ActionType.PartyLeave, ["leaveparty"] = ActionType.PartyLeave, ["離隊"] = ActionType.PartyLeave, ["退出隊伍"] = ActionType.PartyLeave,
                ["wait"] = ActionType.BattleWait, ["待機"] = ActionType.BattleWait, ["結束"] = ActionType.BattleWait, ["end"] = ActionType.BattleWait,
                ["auto"] = ActionType.SetAuto, ["自動"] = ActionType.SetAuto, ["掛機"] = ActionType.SetAuto,
                ["manual"] = ActionType.SetManual, ["手動"] = ActionType.SetManual,
                ["ai"] = ActionType.SetAi, ["軍師"] = ActionType.SetAi,
                ["n"] = ActionType.MoveCompass, ["north"] = ActionType.MoveCompass, ["北"] = ActionType.MoveCompass,
                ["s"] = ActionType.MoveCompass, ["south"] = ActionType.MoveCompass, ["南"] = ActionType.MoveCompass,
                ["e"] = ActionType.MoveCompass, ["east"] = ActionType.MoveCompass, ["東"] = ActionType.MoveCompass, ["东"] = ActionType.MoveCompass,
                ["w"] = ActionType.MoveCompass, ["west"] = ActionType.MoveCompass, ["西"] = ActionType.MoveCompass
            };

        private static readonly string[] PrefixVerbs =
        {
            "攻擊", "attack", "kill", "hit", "打",
            "邀請", "invite",
            "挑戰", "challenge", "pk",
            "裝備", "equip",
            "使用", "use",
            "說", "say", "'",
            "移動", "move", "goto",
            "撿起", "拾取", "pickup", "get", "take",
            "打開", "open",
            "購買", "buy",
            "設定金鑰", "setkey", "aiconfig"
        };

        public static ActionCommand Parse(string? line)
        {
            var raw = line ?? "";
            var text = Normalize(raw);
            var cmd = new ActionCommand { Raw = raw, Type = ActionType.Unknown };
            if (text.Length == 0)
            {
                cmd.Type = ActionType.Look;
                return cmd;
            }

            Direction compass;
            if (Directions.TryParse(text, out compass))
            {
                cmd.Type = ActionType.MoveCompass;
                cmd.Compass = compass;
                return cmd;
            }

            ActionType exact;
            if (Exact.TryGetValue(text, out exact))
            {
                cmd.Type = exact;
                if (exact == ActionType.MoveCompass)
                {
                    Directions.TryParse(text, out compass);
                    cmd.Compass = compass;
                }

                return cmd;
            }

            string verb;
            string rest;
            SplitVerb(text, out verb, out rest);

            if (Directions.TryParse(verb, out compass) && rest.Length == 0)
            {
                cmd.Type = ActionType.MoveCompass;
                cmd.Compass = compass;
                return cmd;
            }

            if (Exact.TryGetValue(verb, out exact) && rest.Length == 0)
            {
                cmd.Type = exact;
                return cmd;
            }

            return ParseVerb(cmd, verb, rest, text);
        }

        private static ActionCommand ParseVerb(ActionCommand cmd, string verb, string rest, string text)
        {
            var v = verb.ToLowerInvariant();

            if (v == "攻擊" || v == "attack" || v == "kill" || v == "hit" || v == "打")
            {
                cmd.Type = ActionType.Attack;
                cmd.Argument = rest;
                TryParseCoords(rest, cmd);
                return cmd;
            }

            if (v == "邀請" || v == "invite")
            {
                cmd.Type = ActionType.PartyInvite;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "挑戰" || v == "challenge" || v == "pk")
            {
                cmd.Type = ActionType.ArenaChallenge;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "裝備" || v == "equip")
            {
                cmd.Type = ActionType.Equip;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "使用" || v == "use")
            {
                cmd.Type = ActionType.UseItem;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "說" || v == "say" || verb == "'")
            {
                cmd.Type = ActionType.Say;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "移動" || v == "move" || v == "goto")
            {
                cmd.Type = ActionType.BattleMove;
                cmd.Argument = rest;
                TryParseCoords(rest, cmd);
                Direction d;
                if (Directions.TryParse(rest, out d))
                {
                    cmd.Compass = d;
                }

                return cmd;
            }

            if (v == "撿起" || v == "拾取" || v == "pickup" || v == "get" || v == "take" || v == "撿")
            {
                cmd.Type = ActionType.Pickup;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "打開" || v == "open" || v == "開")
            {
                cmd.Type = ActionType.OpenChest;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "購買" || v == "buy")
            {
                cmd.Type = ActionType.BuyPotion;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "設定金鑰" || v == "setkey" || v == "aiconfig")
            {
                cmd.Type = ActionType.SetAiConfig;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "go" || v == "走" || v == "前往")
            {
                Direction d;
                if (Directions.TryParse(rest, out d))
                {
                    cmd.Type = ActionType.MoveCompass;
                    cmd.Compass = d;
                    return cmd;
                }
            }

            if (v == "進入" && (rest.Contains("地城") || rest.Equals("dungeon", StringComparison.OrdinalIgnoreCase)))
            {
                cmd.Type = ActionType.EnterDungeon;
                return cmd;
            }

            if (v == "離開" && (rest.Contains("地城") || rest.Contains("隊伍") || rest.Length == 0))
            {
                cmd.Type = rest.Contains("隊伍") ? ActionType.PartyLeave : ActionType.LeaveDungeon;
                return cmd;
            }

            if (v == "接受" || v == "accept")
            {
                cmd.Type = ActionType.PartyAccept;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "拒絕" || v == "decline")
            {
                cmd.Type = ActionType.PartyDecline;
                return cmd;
            }

            if (v == "自動" || v == "auto")
            {
                cmd.Type = ActionType.SetAuto;
                cmd.Argument = rest;
                return cmd;
            }

            // 中文黏寫：攻擊哥布林、邀請小華
            foreach (var prefix in PrefixVerbs)
            {
                if (text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && text.Length > prefix.Length)
                {
                    var glued = text.Substring(prefix.Length).Trim();
                    return ParseVerb(cmd, prefix, glued, text);
                }
            }

            cmd.Type = ActionType.Unknown;
            cmd.Argument = text;
            return cmd;
        }

        private static void SplitVerb(string text, out string verb, out string rest)
        {
            var idx = text.IndexOf(' ');
            if (idx < 0)
            {
                verb = text;
                rest = "";
                return;
            }

            verb = text.Substring(0, idx);
            rest = text.Substring(idx + 1).Trim();
        }

        private static void TryParseCoords(string rest, ActionCommand cmd)
        {
            if (string.IsNullOrWhiteSpace(rest))
            {
                return;
            }

            var parts = rest.Split(new[] { ' ', ',', '，' }, StringSplitOptions.RemoveEmptyEntries);
            int x, y;
            if (parts.Length >= 2 && int.TryParse(parts[0], out x) && int.TryParse(parts[1], out y))
            {
                cmd.TargetX = x;
                cmd.TargetY = y;
            }
        }

        public static string Normalize(string raw)
        {
            if (raw == null)
            {
                return "";
            }

            var sb = new StringBuilder(raw.Length);
            var prevSpace = false;
            foreach (var ch in raw.Trim())
            {
                var c = ch;
                if (c == '\u3000')
                {
                    c = ' ';
                }

                if (char.IsWhiteSpace(c))
                {
                    if (!prevSpace)
                    {
                        sb.Append(' ');
                        prevSpace = true;
                    }
                }
                else
                {
                    sb.Append(c);
                    prevSpace = false;
                }
            }

            return sb.ToString();
        }
    }
}
