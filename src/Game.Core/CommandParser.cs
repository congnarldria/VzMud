using System;
using System.Collections.Generic;
using System.Text;

namespace Game.Core
{
    /// <summary>
    /// Parses telnet and JSON text into an ActionCommand.
    /// English classic MUD-style verbs are primary. Traditional Chinese aliases still parse,
    /// including glued forms such as 攻擊哥布林.
    /// </summary>
    public static class CommandParser
    {
        private static readonly Dictionary<string, ActionType> Exact =
            new Dictionary<string, ActionType>(StringComparer.OrdinalIgnoreCase)
            {
                ["look"] = ActionType.Look, ["l"] = ActionType.Look, ["看"] = ActionType.Look, ["查看"] = ActionType.Look, ["觀察"] = ActionType.Look,
                ["help"] = ActionType.Help, ["?"] = ActionType.Help, ["說明"] = ActionType.Help, ["幫助"] = ActionType.Help, ["指令"] = ActionType.Help,
                ["score"] = ActionType.Score, ["sc"] = ActionType.Score, ["status"] = ActionType.Status, ["st"] = ActionType.Status, ["狀態"] = ActionType.Status, ["屬性"] = ActionType.Status,
                ["hp"] = ActionType.Hp,
                ["inventory"] = ActionType.Inventory, ["inv"] = ActionType.Inventory, ["i"] = ActionType.Inventory, ["背包"] = ActionType.Inventory, ["物品"] = ActionType.Inventory,
                ["who"] = ActionType.Who, ["在線"] = ActionType.Who, ["線上"] = ActionType.Who, ["誰"] = ActionType.Who,
                ["map"] = ActionType.Map, ["地圖"] = ActionType.Map, ["小地圖"] = ActionType.Map,
                ["quit"] = ActionType.Quit, ["exit"] = ActionType.Quit, ["離開遊戲"] = ActionType.Quit, ["離線"] = ActionType.Quit,
                ["forward"] = ActionType.Forward, ["fwd"] = ActionType.Forward, ["前進"] = ActionType.Forward, ["前"] = ActionType.Forward,
                ["back"] = ActionType.Back, ["backward"] = ActionType.Back, ["後退"] = ActionType.Back, ["後"] = ActionType.Back,
                ["left"] = ActionType.TurnLeft, ["turnleft"] = ActionType.TurnLeft, ["左轉"] = ActionType.TurnLeft, ["左"] = ActionType.TurnLeft,
                ["right"] = ActionType.TurnRight, ["turnright"] = ActionType.TurnRight, ["右轉"] = ActionType.TurnRight, ["右"] = ActionType.TurnRight,
                ["enter"] = ActionType.EnterDungeon, ["dungeon"] = ActionType.EnterDungeon, ["進入地城"] = ActionType.EnterDungeon, ["進地城"] = ActionType.EnterDungeon, ["地城"] = ActionType.EnterDungeon,
                ["leave"] = ActionType.LeaveDungeon, ["town"] = ActionType.LeaveDungeon, ["回城"] = ActionType.LeaveDungeon, ["離開地城"] = ActionType.LeaveDungeon,
                ["open"] = ActionType.OpenChest, ["打開"] = ActionType.OpenChest, ["開箱"] = ActionType.OpenChest,
                ["get"] = ActionType.Pickup, ["pickup"] = ActionType.Pickup, ["take"] = ActionType.Pickup, ["撿起"] = ActionType.Pickup, ["拾取"] = ActionType.Pickup, ["撿"] = ActionType.Pickup,
                ["drop"] = ActionType.Drop, ["丟"] = ActionType.Drop, ["丟下"] = ActionType.Drop,
                ["rest"] = ActionType.Rest, ["休息"] = ActionType.Rest,
                ["list"] = ActionType.ShopList, ["shop"] = ActionType.ShopList,
                ["buy"] = ActionType.BuyPotion, ["購買"] = ActionType.BuyPotion, ["買藥水"] = ActionType.BuyPotion,
                ["accept"] = ActionType.PartyAccept, ["join"] = ActionType.PartyJoin, ["接受"] = ActionType.PartyAccept, ["同意"] = ActionType.PartyAccept,
                ["decline"] = ActionType.PartyDecline, ["拒絕"] = ActionType.PartyDecline,
                ["party"] = ActionType.PartyStatus, ["隊伍"] = ActionType.PartyStatus, ["組隊"] = ActionType.PartyStatus,
                ["disband"] = ActionType.PartyDisband, ["leaveparty"] = ActionType.PartyLeave, ["離隊"] = ActionType.PartyLeave,
                ["wait"] = ActionType.BattleWait, ["待機"] = ActionType.BattleWait, ["end"] = ActionType.BattleWait,
                ["flee"] = ActionType.Flee, ["escape"] = ActionType.Flee, ["逃跑"] = ActionType.Flee, ["逃"] = ActionType.Flee, ["逃走"] = ActionType.Flee,
                ["auto"] = ActionType.SetAuto, ["自動"] = ActionType.SetAuto, ["掛機"] = ActionType.SetAuto,
                ["manual"] = ActionType.SetManual, ["手動"] = ActionType.SetManual,
                ["ai"] = ActionType.SetAi, ["軍師"] = ActionType.SetAi,
                ["lang"] = ActionType.SetLang, ["語言"] = ActionType.SetLang,
                ["unwield"] = ActionType.Unwield,
                ["alias"] = ActionType.Alias, ["h"] = ActionType.History, ["history"] = ActionType.History,
                ["reply"] = ActionType.Reply,
                ["chat"] = ActionType.Chat,
                ["follow"] = ActionType.Follow, ["跟隨"] = ActionType.Follow,
                ["n"] = ActionType.Go, ["s"] = ActionType.Go, ["e"] = ActionType.Go, ["w"] = ActionType.Go,
                ["ne"] = ActionType.Go, ["nw"] = ActionType.Go, ["se"] = ActionType.Go, ["sw"] = ActionType.Go,
                ["u"] = ActionType.Go, ["d"] = ActionType.Go, ["up"] = ActionType.Go, ["down"] = ActionType.Go,
                ["north"] = ActionType.Go, ["south"] = ActionType.Go, ["east"] = ActionType.Go, ["west"] = ActionType.Go,
                ["northeast"] = ActionType.Go, ["northwest"] = ActionType.Go, ["southeast"] = ActionType.Go, ["southwest"] = ActionType.Go,
                ["北"] = ActionType.Go, ["南"] = ActionType.Go, ["東"] = ActionType.Go, ["西"] = ActionType.Go, ["东"] = ActionType.Go,
                ["here"] = ActionType.Here, ["reload"] = ActionType.Reload
            };

        private static readonly string[] PrefixVerbs =
        {
            "攻擊", "attack", "kill", "hit", "打",
            "邀請", "invite",
            "挑戰", "challenge",
            "裝備", "equip", "wield", "wear",
            "使用", "use",
            "說", "say",
            "移動", "move",
            "撿起", "拾取", "pickup", "get", "take",
            "打開", "open",
            "購買", "buy",
            "丟下", "drop",
            "告訴", "tell",
            "跟隨", "follow"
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

            if (text[0] == '\'')
            {
                cmd.Type = ActionType.Say;
                cmd.Argument = text.Length > 1 ? text.Substring(1).Trim() : "";
                return cmd;
            }

            if (TryDir(text, cmd))
            {
                return cmd;
            }

            ActionType exact;
            if (Exact.TryGetValue(text, out exact))
            {
                cmd.Type = exact;
                if (exact == ActionType.Go)
                {
                    FillDir(text, cmd);
                }

                return cmd;
            }

            string verb;
            string rest;
            SplitVerb(text, out verb, out rest);

            if (TryDir(verb, cmd) && rest.Length == 0)
            {
                return cmd;
            }

            if (Exact.TryGetValue(verb, out exact) && rest.Length == 0)
            {
                cmd.Type = exact;
                if (exact == ActionType.Go)
                {
                    FillDir(verb, cmd);
                }

                return cmd;
            }

            return ParseVerb(cmd, verb, rest, text);
        }

        private static ActionCommand ParseVerb(ActionCommand cmd, string verb, string rest, string text)
        {
            var v = verb.ToLowerInvariant();

            if (v == "go" || v == "走" || v == "前往")
            {
                if (TryDir(rest, cmd))
                {
                    return cmd;
                }
            }

            if (v == "look" || v == "l" || v == "看")
            {
                cmd.Type = ActionType.Look;
                cmd.Argument = StripAt(rest);
                return cmd;
            }

            if (v == "kill" || v == "hit" || v == "attack" || v == "攻擊" || v == "打")
            {
                cmd.Type = ActionType.Attack;
                cmd.Argument = rest;
                TryParseCoords(rest, cmd);
                return cmd;
            }

            if (v == "get" || v == "take" || v == "pickup" || v == "撿起" || v == "拾取" || v == "撿")
            {
                cmd.Type = ActionType.Pickup;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "drop" || v == "丟" || v == "丟下")
            {
                cmd.Type = ActionType.Drop;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "give" || v == "給" || v == "給予")
            {
                cmd.Type = ActionType.Give;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "wield" || v == "equip" || v == "裝備")
            {
                cmd.Type = v == "wield" ? ActionType.Wield : ActionType.Equip;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "wear")
            {
                cmd.Type = ActionType.Wear;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "unwield")
            {
                cmd.Type = ActionType.Unwield;
                return cmd;
            }

            if (v == "remove")
            {
                cmd.Type = ActionType.Remove;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "use" || v == "使用")
            {
                cmd.Type = ActionType.UseItem;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "say" || v == "說")
            {
                cmd.Type = ActionType.Say;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "tell" || v == "告訴")
            {
                cmd.Type = ActionType.Tell;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "reply")
            {
                cmd.Type = ActionType.Reply;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "chat")
            {
                cmd.Type = ActionType.Chat;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "emote" || verb == ":")
            {
                cmd.Type = ActionType.Emote;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "follow" || v == "跟隨")
            {
                cmd.Type = ActionType.Follow;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "invite" || v == "邀請")
            {
                cmd.Type = ActionType.PartyInvite;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "party" || v == "隊伍")
            {
                return ParseParty(cmd, rest);
            }

            if (v == "challenge" || v == "pk" || v == "挑戰")
            {
                cmd.Type = ActionType.ArenaChallenge;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "move" || v == "goto" || v == "移動")
            {
                cmd.Type = ActionType.BattleMove;
                cmd.Argument = rest;
                TryParseCoords(rest, cmd);
                if (TryDir(rest, cmd))
                {
                    cmd.Type = ActionType.BattleMove;
                }

                return cmd;
            }

            if (v == "buy" || v == "購買")
            {
                cmd.Type = ActionType.BuyPotion;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "help" || v == "說明")
            {
                cmd.Type = ActionType.Help;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "lang" || v == "語言")
            {
                cmd.Type = ActionType.SetLang;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "alias")
            {
                cmd.Type = ActionType.Alias;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "npc")
            {
                cmd.Type = ActionType.Npc;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "desc")
            {
                cmd.Type = ActionType.Desc;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "ask")
            {
                cmd.Type = ActionType.Ask;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "here")
            {
                cmd.Type = ActionType.Here;
                return cmd;
            }

            if (v == "reload")
            {
                cmd.Type = ActionType.Reload;
                return cmd;
            }

            if (v == "open" || v == "打開")
            {
                cmd.Type = ActionType.OpenChest;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "enter" && (rest.IndexOf("dungeon", StringComparison.OrdinalIgnoreCase) >= 0 || rest.Contains("地城")))
            {
                cmd.Type = ActionType.EnterDungeon;
                return cmd;
            }

            if ((v == "進入") && (rest.Contains("地城") || rest.Equals("dungeon", StringComparison.OrdinalIgnoreCase)))
            {
                cmd.Type = ActionType.EnterDungeon;
                return cmd;
            }

            if (v == "leave" || v == "離開")
            {
                cmd.Type = rest.Contains("隊伍") || rest.IndexOf("party", StringComparison.OrdinalIgnoreCase) >= 0
                    ? ActionType.PartyLeave
                    : ActionType.LeaveDungeon;
                return cmd;
            }

            foreach (var prefix in PrefixVerbs)
            {
                if (text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && text.Length > prefix.Length && text.IndexOf(' ') < 0)
                {
                    var glued = text.Substring(prefix.Length).Trim();
                    return ParseVerb(cmd, prefix, glued, text);
                }
            }

            cmd.Type = ActionType.Unknown;
            cmd.Argument = text;
            return cmd;
        }

        private static ActionCommand ParseParty(ActionCommand cmd, string rest)
        {
            if (string.IsNullOrWhiteSpace(rest))
            {
                cmd.Type = ActionType.PartyStatus;
                return cmd;
            }

            string sub;
            string arg;
            SplitVerb(rest, out sub, out arg);
            var s = sub.ToLowerInvariant();
            if (s == "invite" || s == "邀請")
            {
                cmd.Type = ActionType.PartyInvite;
                cmd.Argument = arg;
                return cmd;
            }

            if (s == "join" || s == "accept" || s == "接受")
            {
                cmd.Type = ActionType.PartyJoin;
                cmd.Argument = arg;
                return cmd;
            }

            if (s == "leave" || s == "離隊")
            {
                cmd.Type = ActionType.PartyLeave;
                return cmd;
            }

            if (s == "disband" || s == "解散")
            {
                cmd.Type = ActionType.PartyDisband;
                return cmd;
            }

            if (s == "follow" || s == "跟隨")
            {
                cmd.Type = ActionType.Follow;
                cmd.Argument = arg;
                return cmd;
            }

            cmd.Type = ActionType.PartyStatus;
            return cmd;
        }

        public static bool TryDir(string text, ActionCommand cmd)
        {
            int dx, dy;
            string token;
            if (!TryDelta(text, out dx, out dy, out token))
            {
                return false;
            }

            cmd.Type = ActionType.Go;
            cmd.Dx = dx;
            cmd.Dy = dy;
            cmd.DirToken = token;
            Direction compass;
            if (Directions.TryParse(token, out compass) || Directions.TryParse(text, out compass))
            {
                cmd.Compass = compass;
                cmd.Type = ActionType.MoveCompass;
            }

            return true;
        }

        public static bool TryDelta(string text, out int dx, out int dy, out string token)
        {
            dx = 0;
            dy = 0;
            token = "";
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }

            switch (text.Trim().ToLowerInvariant())
            {
                case "n": case "north": case "北": dx = 0; dy = -1; token = "n"; return true;
                case "s": case "south": case "南": dx = 0; dy = 1; token = "s"; return true;
                case "e": case "east": case "東": case "东": dx = 1; dy = 0; token = "e"; return true;
                case "w": case "west": case "西": dx = -1; dy = 0; token = "w"; return true;
                case "ne": case "northeast": dx = 1; dy = -1; token = "ne"; return true;
                case "nw": case "northwest": dx = -1; dy = -1; token = "nw"; return true;
                case "se": case "southeast": dx = 1; dy = 1; token = "se"; return true;
                case "sw": case "southwest": dx = -1; dy = 1; token = "sw"; return true;
                case "u": case "up": dx = 0; dy = 0; token = "u"; return true;
                case "d": case "down": dx = 0; dy = 0; token = "d"; return true;
                default: return false;
            }
        }

        private static void FillDir(string text, ActionCommand cmd)
        {
            int dx, dy;
            string token;
            if (TryDelta(text, out dx, out dy, out token))
            {
                cmd.Dx = dx;
                cmd.Dy = dy;
                cmd.DirToken = token;
            }
        }

        private static string StripAt(string rest)
        {
            if (rest.StartsWith("at ", StringComparison.OrdinalIgnoreCase))
            {
                return rest.Substring(3).Trim();
            }

            return rest;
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
                var c = ch == '\u3000' ? ' ' : ch;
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

        public static void SplitId(string argument, out string id, out int index)
        {
            id = (argument ?? "").Trim();
            index = 1;
            if (id.Length == 0)
            {
                return;
            }

            var parts = id.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            int n;
            if (parts.Length >= 2 && int.TryParse(parts[parts.Length - 1], out n) && n > 0)
            {
                index = n;
                id = string.Join(" ", parts, 0, parts.Length - 1);
            }
        }
    }
}
