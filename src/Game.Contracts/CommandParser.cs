using System;
using System.Collections.Generic;
using System.Text;

namespace Game.Core
{
    /// <summary>
    /// Parses telnet and JSON text into an ActionCommand.
    /// Command verbs and targets are English. Display language is separate.
    /// </summary>
    public static class CommandParser
    {
        private static readonly Dictionary<string, ActionType> Exact =
            new Dictionary<string, ActionType>(StringComparer.OrdinalIgnoreCase)
            {
                ["look"] = ActionType.Look, ["l"] = ActionType.Look,
                ["examine"] = ActionType.Look, ["ex"] = ActionType.Look,
                ["help"] = ActionType.Help, ["?"] = ActionType.Help,
                ["score"] = ActionType.Score, ["sc"] = ActionType.Score, ["status"] = ActionType.Status, ["st"] = ActionType.Status,
                ["hp"] = ActionType.Hp,
                ["inventory"] = ActionType.Inventory, ["inv"] = ActionType.Inventory, ["i"] = ActionType.Inventory,
                ["who"] = ActionType.Who,
                ["quit"] = ActionType.Quit, ["exit"] = ActionType.Quit,
                ["forward"] = ActionType.Forward, ["fwd"] = ActionType.Forward,
                ["back"] = ActionType.Back, ["backward"] = ActionType.Back,
                ["left"] = ActionType.TurnLeft, ["turnleft"] = ActionType.TurnLeft,
                ["right"] = ActionType.TurnRight, ["turnright"] = ActionType.TurnRight,
                ["turnaround"] = ActionType.TurnAround, ["aboutface"] = ActionType.TurnAround,
                ["enter"] = ActionType.EnterDungeon, ["dungeon"] = ActionType.EnterDungeon,
                ["leave"] = ActionType.LeaveDungeon, ["out"] = ActionType.LeaveDungeon, ["town"] = ActionType.LeaveDungeon,
                ["open"] = ActionType.OpenChest,
                ["unlock"] = ActionType.UnlockChest,
                ["cast"] = ActionType.Cast,
                ["socket"] = ActionType.Socket, ["insert"] = ActionType.Socket,
                ["unsocket"] = ActionType.Unsocket,
                ["read"] = ActionType.Read, ["enchant"] = ActionType.Read,
                ["chance"] = ActionType.Chance,
                ["rescue"] = ActionType.Rescue,
                ["talk"] = ActionType.Talk,
                ["class"] = ActionType.ClassAdmin,
                ["button"] = ActionType.Button, ["buttons"] = ActionType.Button,
                ["prompt"] = ActionType.Prompt,
                ["eat"] = ActionType.Eat,
                ["feed"] = ActionType.Feed, ["offer"] = ActionType.Feed, ["請吃"] = ActionType.Feed,
                ["get"] = ActionType.Pickup, ["pickup"] = ActionType.Pickup, ["take"] = ActionType.Pickup,
                ["drop"] = ActionType.Drop,
                ["rest"] = ActionType.Rest,
                ["list"] = ActionType.ShopList, ["shop"] = ActionType.ShopList,
                ["buy"] = ActionType.BuyPotion,
                ["sell"] = ActionType.Sell,
                ["accept"] = ActionType.PartyAccept, ["join"] = ActionType.PartyJoin,
                ["decline"] = ActionType.PartyDecline,
                ["party"] = ActionType.PartyStatus,
                ["disband"] = ActionType.PartyDisband, ["leaveparty"] = ActionType.PartyLeave,
                ["wait"] = ActionType.BattleWait, ["end"] = ActionType.BattleWait,
                ["flee"] = ActionType.Flee, ["escape"] = ActionType.Flee,
                ["auto"] = ActionType.SetAuto,
                ["manual"] = ActionType.SetManual,
                ["ai"] = ActionType.SetAi,
                ["lang"] = ActionType.SetLang,
                ["unwield"] = ActionType.Unwield,
                ["alias"] = ActionType.Alias, ["h"] = ActionType.History, ["history"] = ActionType.History,
                ["reply"] = ActionType.Reply,
                ["chat"] = ActionType.Chat,
                ["search"] = ActionType.Search, ["push"] = ActionType.Search, ["pull"] = ActionType.Search, ["touch"] = ActionType.Search,
                ["ptell"] = ActionType.PartyChat, ["gtell"] = ActionType.PartyChat, ["p"] = ActionType.PartyChat,
                ["follow"] = ActionType.Follow,
                ["go"] = ActionType.AutoWalk, ["walk"] = ActionType.AutoWalk,
                ["n"] = ActionType.Go, ["s"] = ActionType.Go, ["e"] = ActionType.Go, ["w"] = ActionType.Go,
                ["ne"] = ActionType.Go, ["nw"] = ActionType.Go, ["se"] = ActionType.Go, ["sw"] = ActionType.Go,
                ["u"] = ActionType.Go, ["d"] = ActionType.Go, ["up"] = ActionType.Go, ["down"] = ActionType.Go,
                ["north"] = ActionType.Go, ["south"] = ActionType.Go, ["east"] = ActionType.Go, ["west"] = ActionType.Go,
                ["northeast"] = ActionType.Go, ["northwest"] = ActionType.Go, ["southeast"] = ActionType.Go, ["southwest"] = ActionType.Go,
                ["here"] = ActionType.Here, ["reload"] = ActionType.Reload,
                ["debug"] = ActionType.Debug,
                ["color"] = ActionType.Color, ["colour"] = ActionType.Color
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
            if (text.Equals("consider", StringComparison.OrdinalIgnoreCase) ||
                text.Equals("track", StringComparison.OrdinalIgnoreCase))
            {
                cmd.Type = text.Equals("consider", StringComparison.OrdinalIgnoreCase) ? ActionType.Consider : ActionType.Track;
                return cmd;
            }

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

            if (v == "turn" || v == "face")
            {
                var dir = rest.Trim().ToLowerInvariant();
                if (dir == "left" || dir == "l") cmd.Type = ActionType.TurnLeft;
                else if (dir == "right" || dir == "r") cmd.Type = ActionType.TurnRight;
                else if (dir == "around" || dir == "back" || dir == "behind" || dir == "180") cmd.Type = ActionType.TurnAround;
                else if (Directions.TryParse(dir, out var faceDir))
                {
                    cmd.Type = ActionType.TurnAround;
                    cmd.Argument = Directions.ToGlyph(faceDir);
                }

                return cmd;
            }

            if (v == "go" || v == "walk")
            {
                if (TryDir(rest, cmd))
                {
                    return cmd;
                }
                cmd.Type = ActionType.AutoWalk;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "look" || v == "l" || v == "examine" || v == "ex")
            {
                cmd.Type = ActionType.Look;
                cmd.Argument = StripAt(rest);
                return cmd;
            }

            if (v == "kill" || v == "hit" || v == "attack")
            {
                cmd.Type = ActionType.Attack;
                cmd.Argument = rest;
                TryParseCoords(rest, cmd);
                return cmd;
            }

            if (v == "get" || v == "take" || v == "pickup")
            {
                cmd.Type = ActionType.Pickup;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "drop")
            {
                cmd.Type = ActionType.Drop;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "give")
            {
                cmd.Type = ActionType.Give;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "wield" || v == "equip")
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

            if (v == "use")
            {
                cmd.Type = ActionType.UseItem;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "say")
            {
                cmd.Type = ActionType.Say;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "tell")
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

            if (v == "search" || v == "push" || v == "pull" || v == "touch")
            {
                cmd.Type = ActionType.Search;
                cmd.Argument = v == "search" ? rest : (v + " " + rest).Trim();
                return cmd;
            }

            if (v == "ptell" || v == "gtell" || v == "p")
            {
                cmd.Type = ActionType.PartyChat;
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

            if (v == "follow")
            {
                cmd.Type = ActionType.Follow;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "invite")
            {
                cmd.Type = ActionType.PartyInvite;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "party")
            {
                return ParseParty(cmd, rest);
            }

            if (v == "challenge" || v == "pk")
            {
                cmd.Type = ActionType.ArenaChallenge;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "move" || v == "goto")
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

            if (v == "sell")
            {
                cmd.Type = ActionType.Sell;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "buy")
            {
                cmd.Type = ActionType.BuyPotion;
                cmd.Argument = rest;
                return cmd;
            }


            if (v == "map")
            {
                cmd.Type = ActionType.Map;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "open" && (rest.Equals("door", StringComparison.OrdinalIgnoreCase) || rest.StartsWith("door ", StringComparison.OrdinalIgnoreCase)))
            {
                cmd.Type = ActionType.OpenDoor;
                cmd.Argument = rest.Length > 4 ? rest.Substring(4).Trim() : "";
                return cmd;
            }

            if (v == "close")
            {
                cmd.Type = ActionType.CloseDoor;
                var arg = rest;
                if (arg.Equals("door", StringComparison.OrdinalIgnoreCase)) arg = "";
                else if (arg.StartsWith("door ", StringComparison.OrdinalIgnoreCase)) arg = arg.Substring(5).Trim();
                cmd.Argument = arg;
                return cmd;
            }

            if (v == "unlock" && (rest.Equals("door", StringComparison.OrdinalIgnoreCase) || rest.StartsWith("door ", StringComparison.OrdinalIgnoreCase)))
            {
                cmd.Type = ActionType.UnlockDoor;
                cmd.Argument = rest.Length > 4 ? rest.Substring(4).Trim() : "";
                return cmd;
            }

            if (v == "disarm")
            {
                cmd.Type = ActionType.Disarm;
                var arg = rest;
                if (arg.Equals("trap", StringComparison.OrdinalIgnoreCase)) arg = "";
                else if (arg.StartsWith("trap ", StringComparison.OrdinalIgnoreCase)) arg = arg.Substring(5).Trim();
                cmd.Argument = arg;
                return cmd;
            }



            if (v == "consider")
            {
                cmd.Type = ActionType.Consider;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "track")
            {
                cmd.Type = ActionType.Track;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "trade")
            {
                // trade <player> <item>: transfer the named item (or gold) to that player.
                string who;
                string what;
                var cut = rest.IndexOf(' ');
                who = cut < 0 ? rest.Trim() : rest.Substring(0, cut).Trim();
                what = cut < 0 ? "" : rest.Substring(cut + 1).Trim();
                cmd.Type = ActionType.Give;
                cmd.Argument = what + " to " + who;
                return cmd;
            }

            if (v == "profile" || v == "finger")
            {
                cmd.Type = ActionType.Profile;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "describe" || v == "bio")
            {
                cmd.Type = ActionType.Describe;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "guild")
            {
                cmd.Type = ActionType.Guild;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "faction" || v == "nation")
            {
                cmd.Type = ActionType.Affiliation;
                cmd.Argument = v + (string.IsNullOrEmpty(rest) ? "" : " " + rest);
                return cmd;
            }

            if (v == "tracks" || (v == "examine" && rest.StartsWith("track", StringComparison.OrdinalIgnoreCase)))
            {
                cmd.Type = ActionType.Tracks;
                cmd.Argument = v == "tracks" ? rest : "";
                return cmd;
            }

            if (v == "scry" || v == "clairvoyance" || v == "reveal")
            {
                cmd.Type = ActionType.Scry;
                cmd.Argument = v + (string.IsNullOrEmpty(rest) ? "" : " " + rest);
                return cmd;
            }

            if (v == "skillinfo")
            {
                cmd.Type = ActionType.SkillInfo;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "skills")
            {
                cmd.Type = ActionType.Skills;
                cmd.Argument = rest;
                return cmd;
            }


            if (v == "train" || v == "practice")
            {
                cmd.Type = ActionType.Train;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "apprentice")
            {
                cmd.Type = ActionType.Apprentice;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "summon" || v == "tame" || v == "raise")
            {
                cmd.Type = ActionType.Summon;
                cmd.Argument = v + (string.IsNullOrEmpty(rest) ? "" : " " + rest);
                return cmd;
            }

            if (v == "stabilize")
            {
                cmd.Type = ActionType.Stabilize;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "dumpplacements")
            {
                cmd.Type = ActionType.DumpPlacements;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "learn")
            {
                cmd.Type = ActionType.Learn;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "afk")
            {
                cmd.Type = ActionType.Afk;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "shutdown" || v == "reboot")
            {
                cmd.Type = ActionType.Shutdown;
                cmd.Argument = v + (string.IsNullOrEmpty(rest) ? "" : " " + rest);
                return cmd;
            }

            if (v == "mark")
            {
                cmd.Type = ActionType.Mark;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "help")
            {
                cmd.Type = ActionType.Help;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "lang")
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

            if (v == "talk")
            {
                cmd.Type = ActionType.Talk;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "class")
            {
                cmd.Type = ActionType.ClassAdmin;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "button" || v == "buttons")
            {
                cmd.Type = ActionType.Button;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "prompt")
            {
                cmd.Type = ActionType.Prompt;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "feed" || v == "offer" || v == "請吃")
            {
                cmd.Type = ActionType.Feed;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "eat")
            {
                cmd.Type = ActionType.Eat;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "join")
            {
                cmd.Type = ActionType.PartyJoin;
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
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "debug")
            {
                cmd.Type = ActionType.Debug;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "color" || v == "colour")
            {
                cmd.Type = ActionType.Color;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "open")
            {
                cmd.Type = ActionType.OpenChest;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "unlock")
            {
                cmd.Type = ActionType.UnlockChest;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "cast")
            {
                cmd.Type = ActionType.Cast;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "socket" || v == "insert")
            {
                cmd.Type = ActionType.Socket;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "unsocket")
            {
                cmd.Type = ActionType.Unsocket;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "read" || v == "enchant")
            {
                cmd.Type = ActionType.Read;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "chance")
            {
                cmd.Type = ActionType.Chance;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "rescue")
            {
                cmd.Type = ActionType.Rescue;
                cmd.Argument = rest;
                return cmd;
            }

            if (v == "enter" && rest.IndexOf("dungeon", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                cmd.Type = ActionType.EnterDungeon;
                return cmd;
            }

            if (v == "leave")
            {
                cmd.Type = rest.IndexOf("party", StringComparison.OrdinalIgnoreCase) >= 0
                    ? ActionType.PartyLeave
                    : ActionType.LeaveDungeon;
                return cmd;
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
            if (s == "invite")
            {
                cmd.Type = ActionType.PartyInvite;
                cmd.Argument = arg;
                return cmd;
            }

            if (s == "join" || s == "accept")
            {
                cmd.Type = ActionType.PartyJoin;
                cmd.Argument = arg;
                return cmd;
            }

            if (s == "leave")
            {
                cmd.Type = ActionType.PartyLeave;
                return cmd;
            }

            if (s == "disband")
            {
                cmd.Type = ActionType.PartyDisband;
                return cmd;
            }

            if (s == "follow")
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
                case "n": case "north": dx = 0; dy = -1; token = "n"; return true;
                case "s": case "south": dx = 0; dy = 1; token = "s"; return true;
                case "e": case "east": dx = 1; dy = 0; token = "e"; return true;
                case "w": case "west": dx = -1; dy = 0; token = "w"; return true;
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

            var parts = rest.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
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
