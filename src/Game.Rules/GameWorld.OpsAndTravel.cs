using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Game.Core
{
    public sealed partial class GameWorld
    {
        public bool ShutdownTriggered { get; private set; }
        public bool RebootRequested { get; private set; }
        private long _shutdownAtMs;
        private int _lastShutdownAnnouncedSec = -1;
        private string _shutdownReason = "";

        // =====================================================================
        // Unlimited Occupancy & Passing-Through Congestion Rule
        // =====================================================================

        public bool IsUnlimitedOccupancy(string mapId, int x, int y)
        {
            var list = _state.Content.World?.UnlimitedOccupancyTiles;
            if (list == null || list.Count == 0) return false;
            var key = MapIds.ExploreKey(mapId, x, y);
            return list.Any(k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase));
        }

        public bool CountsTowardOccupancy(PlayerState p)
        {
            if (p == null || !p.Online) return false;
            if (p.IsLinkDead || p.IsAfk || p.PassingThrough) return false;
            return true;
        }

        public int CountSettledOnDungeonTile(int x, int y)
        {
            var count = 0;
            foreach (var p in _state.Players.Values)
            {
                if (p.Character.Area == AreaKind.Dungeon && p.Character.X == x && p.Character.Y == y && CountsTowardOccupancy(p))
                {
                    count++;
                }
            }
            // Owner rule: occupancy cap counts ONLY settled real player characters!
            return count;
        }

        public static bool IsActionAllowedWhilePassingThrough(ActionType type)
        {
            switch (type)
            {
                case ActionType.MoveCompass:
                case ActionType.Forward:
                case ActionType.Back:
                case ActionType.TurnLeft:
                case ActionType.TurnRight:
                case ActionType.TurnAround:
                case ActionType.Go:
                case ActionType.Look:
                case ActionType.Say:
                case ActionType.PartyChat:
                case ActionType.Chat:
                case ActionType.Tell:
                case ActionType.Reply:
                case ActionType.Map:
                case ActionType.Status:
                case ActionType.Score:
                case ActionType.Hp:
                case ActionType.Who:
                case ActionType.Help:
                case ActionType.Quit:
                case ActionType.LeaveDungeon:
                    return true;
                default:
                    return false;
            }
        }

        private void ClearPassingThrough(PlayerState p)
        {
            p.PassingThrough = false;
            p.PassingThroughSinceMs = 0;
        }

        private void TickPassingThrough(CommandResult result)
        {
            var now = _state.Clock.NowMs;
            var limitMs = Math.Max(1, _state.Content.World?.PassingThroughSeconds ?? 10) * 1000L;
            foreach (var p in _state.Players.Values)
            {
                if (!p.Online || !p.PassingThrough) continue;
                if (p.Character.Area != AreaKind.Dungeon)
                {
                    ClearPassingThrough(p);
                    continue;
                }
                if (now - p.PassingThroughSinceMs >= limitMs)
                {
                    var backX = p.PassingThroughFromX;
                    var backY = p.PassingThroughFromY;
                    if (Map.Walkable(backX, backY))
                    {
                        p.Character.X = backX;
                        p.Character.Y = backY;
                    }
                    ClearPassingThrough(p);
                    var lang = Lang(p);
                    result.Add(p.Name, Loc.IsChinese(lang)
                        ? "此格過於擁擠，你停留太久被擠回了上一格。"
                        : "The tile is too crowded — you stayed too long and were pushed back to where you came from.");
                }
            }
        }

        // =====================================================================
        // AFK & Link-Dead State + Status Tags (FIRST in tag order!)
        // =====================================================================

        public string FormatPlayerTag(string viewerLang, PlayerState p)
        {
            var sb = new StringBuilder();
            sb.Append(EntityLabel.Player(p.Name));
            if (IsGod(p))
            {
                sb.Append(" ").Append(GodTag(p, viewerLang));
            }
            var zh = Loc.IsChinese(viewerLang);
            if (p.IsLinkDead)
            {
                sb.Append(" ").Append(ColorMarkup.Wrap("status.afk", zh ? "(斷線)" : "(Linkdead)"));
            }
            if (p.IsAfk)
            {
                sb.Append(" ").Append(ColorMarkup.Wrap("status.afk", zh ? "(掛機)" : "(AFK)"));
            }
            var statusTags = EffectText.TagsForStatuses(p.Character.Statuses, viewerLang);
            if (!string.IsNullOrEmpty(statusTags))
            {
                sb.Append(" ").Append(statusTags);
            }
            return sb.ToString();
        }

        public string BuildAfkLinkDeadTagPlain(string viewerLang, PlayerState p)
        {
            var zh = Loc.IsChinese(viewerLang);
            var parts = new List<string>();
            if (p.IsLinkDead) parts.Add(zh ? "(斷線)" : "(Linkdead)");
            if (p.IsAfk) parts.Add(zh ? "(掛機)" : "(AFK)");
            return string.Join(" ", parts);
        }

        private void TouchPlayerActivity(CommandResult result, PlayerState player, ActionType type)
        {
            var now = _state.Clock.NowMs;
            player.LastInputMs = now;
            if (player.IsAfk && type != ActionType.Afk)
            {
                player.IsAfk = false;
                player.AfkMessage = "";
                var lang = Lang(player);
                result.Add(player.Name, Loc.IsChinese(lang) ? "你已解除掛機狀態。" : "You are no longer AFK.");
            }
        }

        private void HandleAfk(CommandResult result, PlayerState player, string arg)
        {
            var lang = Lang(player);
            player.IsAfk = true;
            player.AfkMessage = (arg ?? "").Trim();
            player.LastInputMs = _state.Clock.NowMs;
            if (string.IsNullOrEmpty(player.AfkMessage))
            {
                result.Add(player.Name, Loc.IsChinese(lang) ? "你已設為掛機 (AFK)。輸入任意指令即可解除。" : "You are now AFK. Any input will clear AFK.");
            }
            else
            {
                result.Add(player.Name, Loc.IsChinese(lang)
                    ? $"你已設為掛機 (AFK)：{player.AfkMessage}"
                    : $"You are now AFK: {player.AfkMessage}");
            }
        }

        /// <summary>Called by the server when a socket drops without 'quit'. Keeps character in world for LinkDeadSeconds (120s).</summary>
        public CommandResult MarkLinkDead(string name)
        {
            lock (_state.Sync)
            {
                var result = new CommandResult();
                var player = Find(name);
                if (player == null || !player.Online) return result;
                player.IsLinkDead = true;
                player.LinkDeadSinceMs = _state.Clock.NowMs;
                var msgEn = $"{player.Name} lost connection.";
                var msgZh = $"{player.Name} 斷線了。";
                result.Add(player.Name, Loc.IsChinese(Lang(player)) ? msgZh : msgEn, MessageScope.OthersOnTile);
                return result;
            }
        }

        private void TickAfkAndLinkDead(CommandResult result)
        {
            var now = _state.Clock.NowMs;
            var afkMs = Math.Max(1, _state.Content.World?.AfkIdleMinutes ?? 5) * 60_000L;
            var defaultLdMs = Math.Max(1, _state.Content.World?.LinkDeadSeconds ?? 120) * 1000L;
            var toRemove = new List<string>();

            foreach (var p in _state.Players.Values)
            {
                if (!p.Online) continue;
                if (p.IsLinkDead)
                {
                    var ldMs = p.LinkDeadGraceSeconds > 0 ? p.LinkDeadGraceSeconds * 1000L : defaultLdMs;
                    if (now - p.LinkDeadSinceMs >= ldMs)
                    {
                        toRemove.Add(p.Name);
                    }
                    continue;
                }

                if (!p.IsAfk && p.LastInputMs > 0 && now - p.LastInputMs >= afkMs)
                {
                    p.IsAfk = true;
                    var lang = Lang(p);
                    result.Add(p.Name, Loc.IsChinese(lang) ? "因長時間未操作，你已進入掛機 (AFK) 狀態。" : "You are now AFK due to inactivity.");
                }
            }

            foreach (var name in toRemove)
            {
                var p = Find(name);
                if (p == null) continue;
                p.IsLinkDead = false;
                if (p.PartyId != null) RemoveFromParty(result, p, true);
                DesummonAllCompanions(p);
                p.Online = false;
                p.FollowTarget = null;
                PersistExplored(p);
                result.Add(p.Name, Loc.F(Lang(p), "login.leaveWorld", p.Name), MessageScope.OthersOnTile);
            }
        }

        // =====================================================================
        // Scroll of Town Return (回城卷軸)
        // =====================================================================

        private bool TryReadTownReturnScroll(CommandResult result, PlayerState player, string arg)
        {
            var raw = (arg ?? "").Trim().ToLowerInvariant();
            if (!raw.Contains("return") && !raw.Contains("回城")) return false;

            var lang = Lang(player);
            if (player.BattleId != null)
            {
                result.Add(player.Name, Loc.IsChinese(lang) ? "戰鬥中無法詠唱回城卷軸！" : "You cannot read a Scroll of Town Return during combat!");
                result.Ok = false;
                return true;
            }

            var scroll = player.Character.Inventory.FirstOrDefault(i =>
                string.Equals(i.Id, "town-return-scroll", StringComparison.OrdinalIgnoreCase) ||
                i.Name.IndexOf("Town Return", StringComparison.OrdinalIgnoreCase) >= 0);
            if (scroll == null)
            {
                result.Add(player.Name, Loc.IsChinese(lang) ? "你的背包裡沒有回城卷軸。" : "You do not have a Scroll of Town Return.");
                result.Ok = false;
                return true;
            }

            player.Character.Inventory.Remove(scroll);
            var castMs = Math.Max(0, _state.Content.World?.TownReturnCastMs ?? 3000);
            player.ReturnCastIncludeParty = raw.Contains("party") || !string.IsNullOrWhiteSpace(player.PartyId);

            if (castMs == 0)
            {
                CompleteTownReturn(result, player);
                return true;
            }

            player.ReturnCastCompletesAtMs = _state.Clock.NowMs + castMs;
            var secs = Math.Max(1, (int)Math.Ceiling(castMs / 1000.0));
            result.Add(player.Name, Loc.IsChinese(lang)
                ? $"你展開{ItemText(scroll, lang)}開始詠唱（{secs} 秒，進入戰鬥會中斷）……"
                : $"You unroll {ItemText(scroll, lang)} and begin chanting ({secs}s — combat will interrupt)...");
            return true;
        }

        private void InterruptTownReturn(CommandResult result, PlayerState player)
        {
            if (player.ReturnCastCompletesAtMs <= 0) return;
            player.ReturnCastCompletesAtMs = 0;
            var lang = Lang(player);
            result.Add(player.Name, Loc.IsChinese(lang)
                ? ColorMarkup.Wrap("error", "你的回城卷軸詠唱被戰鬥中斷了！")
                : ColorMarkup.Wrap("error", "Your Scroll of Town Return cast was interrupted by combat!"));
        }

        private void TickTownReturn(CommandResult result)
        {
            var now = _state.Clock.NowMs;
            foreach (var p in _state.Players.Values)
            {
                if (!p.Online || p.ReturnCastCompletesAtMs <= 0) continue;
                if (p.BattleId != null)
                {
                    InterruptTownReturn(result, p);
                    continue;
                }
                if (now >= p.ReturnCastCompletesAtMs)
                {
                    CompleteTownReturn(result, p);
                }
            }
        }

        private void CompleteTownReturn(CommandResult result, PlayerState player)
        {
            player.ReturnCastCompletesAtMs = 0;
            var toMove = new List<PlayerState> { player };
            if (player.ReturnCastIncludeParty && !string.IsNullOrWhiteSpace(player.PartyId))
            {
                foreach (var m in PartyMembers(player))
                {
                    if (!ReferenceEquals(m, player) && m.Online && (SameMap(player, m) && player.Character.X == m.Character.X && player.Character.Y == m.Character.Y) && m.BattleId == null)
                    {
                        toMove.Add(m);
                    }
                }
            }

            foreach (var m in toMove)
            {
                ClearPassingThrough(m);
                m.Character.Area = AreaKind.Town;
                m.Character.TownRoom = TownRoom.Square;
                m.Character.X = Town.StartX;
                m.Character.Y = Town.StartY;
                Reveal(m);
                var lang = Lang(m);
                result.Add(m.Name, Loc.IsChinese(lang)
                    ? ColorMarkup.Wrap("positive", "一陣柔和白光閃過，你回到了城鎮中央廣場（回城點）！")
                    : ColorMarkup.Wrap("positive", "In a flash of warm white light, you return to Town Square (Return Point)!"));
            }
        }

        // =====================================================================
        // Admin Shutdown / Reboot Countdown
        // =====================================================================

        private void HandleShutdown(CommandResult result, PlayerState player, string arg)
        {
            var lang = Lang(player);
            var parts = (arg ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var isReboot = parts.Length > 0 && parts[0].Equals("reboot", StringComparison.OrdinalIgnoreCase);
            var seconds = 30;
            var reasonIdx = 1;
            if (parts.Length >= 2 && int.TryParse(parts[1], out var parsedSec) && parsedSec >= 0)
            {
                seconds = parsedSec;
                reasonIdx = 2;
            }
            var reason = parts.Length > reasonIdx ? string.Join(" ", parts.Skip(reasonIdx)) : "";

            RebootRequested = isReboot;
            _shutdownReason = reason;
            _shutdownAtMs = _state.Clock.NowMs + seconds * 1000L;
            _lastShutdownAnnouncedSec = seconds;

            var labelEn = isReboot ? "reboot" : "shutdown";
            var labelZh = isReboot ? "重新啟動" : "關閉";
            var rSuffix = string.IsNullOrWhiteSpace(reason) ? "" : $" ({reason})";
            var msg = Loc.IsChinese(lang)
                ? ColorMarkup.Wrap("system", $"[系統公告] 伺服器將於 {seconds} 秒後{labelZh}{rSuffix}。")
                : ColorMarkup.Wrap("system", $"[System] Server {labelEn} in {seconds}s{rSuffix}.");
            result.Add(player.Name, msg, MessageScope.All);
            if (seconds == 0)
            {
                ShutdownTriggered = true;
            }
        }

        private void TickShutdown(CommandResult result)
        {
            if (_shutdownAtMs <= 0 || ShutdownTriggered) return;
            var remMs = _shutdownAtMs - _state.Clock.NowMs;
            if (remMs <= 0)
            {
                ShutdownTriggered = true;
                var msg = ColorMarkup.Wrap("system", RebootRequested ? "[System] Server rebooting now." : "[System] Server shutting down now.");
                var any = _state.Players.Values.FirstOrDefault(p => p.Online);
                if (any != null) result.Add(any.Name, msg, MessageScope.All);
                return;
            }

            var remSec = (int)Math.Ceiling(remMs / 1000.0);
            if (remSec != _lastShutdownAnnouncedSec && (remSec == 60 || remSec == 30 || remSec == 10 || remSec <= 5))
            {
                _lastShutdownAnnouncedSec = remSec;
                var any = _state.Players.Values.FirstOrDefault(p => p.Online);
                if (any != null)
                {
                    var label = RebootRequested ? "reboot" : "shutdown";
                    result.Add(any.Name, ColorMarkup.Wrap("system", $"[System] Server {label} in {remSec}s."), MessageScope.All);
                }
            }
        }
    }
}
