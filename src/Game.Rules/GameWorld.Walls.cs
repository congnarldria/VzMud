using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Game.Core
{
    public sealed partial class GameWorld
    {
        private bool HandleWallTurnOrBump(CommandResult result, PlayerState player, Direction dir)
        {
            if (TryTraverseSecretPassage(result, player, dir)) return true;
            var lang = Lang(player);
            if (player.Character.Facing != dir)
            {
                player.Character.Facing = dir;
                var dirName = Loc.DirectionName(lang, dir);
                result.Add(player.Name, Loc.IsChinese(lang)
                    ? $"你轉身面向{dirName}。"
                    : $"You turn to face {dirName}.");
                return true;
            }

            // Already facing this wall -> bump with a small flavour variant
            var hash = unchecked((player.Character.X * 31) ^ (player.Character.Y * 17) ^ ((int)dir * 13));
            var idx = (int)((uint)hash % 3u);
            string msg;
            if (Loc.IsChinese(lang))
            {
                msg = idx == 0 ? "你撞上了冰冷的石牆。"
                    : idx == 1 ? "你一頭撞在牆壁上，塵土簌簌落下。"
                    : "你撞上了牆壁，前方無路可通。";
            }
            else
            {
                msg = idx == 0 ? "You bump into the wall."
                    : idx == 1 ? "You bump into the wall, shaking loose a pinch of dust."
                    : "You bump into the wall; solid stone blocks the way.";
            }
            player.BumpSerial++;
            result.Add(player.Name, msg);
            result.Ok = false;
            return true;
        }

        private bool TryLookDirectionOrWall(CommandResult result, PlayerState player, string argument)
        {
            var raw = (argument ?? "").Trim();
            if (string.IsNullOrEmpty(raw)) return false;

            Direction dir;
            var isWallExplicit = false;
            if (string.Equals(raw, "wall", StringComparison.OrdinalIgnoreCase))
            {
                dir = player.Character.Facing;
                isWallExplicit = true;
            }
            else if (raw.StartsWith("wall ", StringComparison.OrdinalIgnoreCase))
            {
                if (!Directions.TryParse(raw.Substring(5).Trim(), out dir)) return false;
                isWallExplicit = true;
            }
            else if (!Directions.TryParse(raw, out dir))
            {
                return false;
            }

            if (player.Character.Area == AreaKind.Town && !isWallExplicit)
            {
                result.Add(player.Name, DescribeTownLookDirection(player, dir));
                return true;
            }

            var lang = Lang(player);
            Directions.Offset(dir, out var dx, out var dy);
            var nx = player.Character.X + dx;
            var ny = player.Character.Y + dy;
            var dirName = Loc.DirectionName(lang, dir);

            bool isWall;
            if (player.Character.Area == AreaKind.Dungeon)
            {
                isWall = !Map.Walkable(nx, ny) || IsTileBlockedByWall(nx, ny);
            }
            else
            {
                var am = CurrentAreaMap(player);
                isWall = !am.InBounds(nx, ny) || !am[nx, ny].Walkable;
            }

            if (!isWall)
            {
                if (isWallExplicit)
                {
                    result.Add(player.Name, Loc.IsChinese(lang)
                        ? $"{dirName}方不是牆壁，而是一條通路。"
                        : $"There is no wall to the {dirName}; the passage is open.");
                    return true;
                }

                // Describe what is visible beyond this exit
                if (player.Character.Area == AreaKind.Dungeon)
                {
                    var next = Map[nx, ny];
                    var sb = new StringBuilder();
                    sb.AppendLine(Loc.IsChinese(lang)
                        ? $"你朝{dirName}方望去，通道通往 ({nx},{ny})："
                        : $"Looking {dirName}, the passage leads to ({nx},{ny}):");
                    sb.Append(TileDescription(player, next));
                    if (next.HasMonsters) sb.Append(Loc.IsChinese(lang) ? " 那裡似乎有怪物在蠢動。" : " Something stirs there.");
                    result.Add(player.Name, sb.ToString().TrimEnd());
                }
                else
                {
                    var nextKind = AreaMap.KindName(CurrentAreaMap(player)[nx, ny]);
                    result.Add(player.Name, Loc.IsChinese(lang)
                        ? $"你朝{dirName}方望去，可見通往 {nextKind} 的街道。"
                        : $"Looking {dirName}, the way opens toward {nextKind}.");
                }
                return true;
            }

            // Deterministic wall description per (mapId, x, y, side)
            var mapId = CurrentMapId(player);
            var h = HashWall(mapId, player.Character.X, player.Character.Y, dir);
            var descs = Content.World?.WallDescriptions;
            string wallText;
            if (descs != null && descs.Count > 0)
            {
                var picked = descs[(int)((uint)h % (uint)descs.Count)];
                wallText = Loc.IsChinese(lang) ? picked.Zh : picked.En;
            }
            else
            {
                wallText = Loc.IsChinese(lang) ? "一面堅實的石牆擋住了去路。" : "A solid stone wall blocks the way.";
            }

            var sbWall = new StringBuilder();
            sbWall.AppendLine(Loc.IsChinese(lang) ? $"【{dirName}側牆壁】{wallText}" : $"[{dirName} wall] {wallText}");

            // Occasional deterministic special wall feature (~35% of walls)
            var feats = Content.World?.WallFeatures;
            if (feats != null && feats.Count > 0 && ((uint)(h >> 8) % 100u) < 35u)
            {
                var feat = feats[(int)((uint)(h >> 16) % (uint)feats.Count)];
                sbWall.Append(Loc.IsChinese(lang) ? feat.Zh : feat.En);
            }

            result.Add(player.Name, sbWall.ToString().TrimEnd());
            return true;
        }


        private readonly Dictionary<string, long> _searchCooldowns = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

        private SecretPassageDef? FindSecretPassage(string mapId, int x, int y, Direction dir)
        {
            var list = Content.World?.SecretPassages;
            if (list == null) return null;
            var sideStr = Directions.ToGlyph(dir);
            foreach (var sp in list)
            {
                if (sp == null) continue;
                if (string.Equals(sp.MapId, mapId, StringComparison.OrdinalIgnoreCase) &&
                    sp.X == x && sp.Y == y &&
                    Directions.TryParse(sp.Side, out var spDir) && spDir == dir)
                {
                    return sp;
                }
            }
            return null;
        }

        private bool HasDiscoveredSecret(PlayerState player, string secretId)
        {
            if (player.Character.DiscoveredSecrets == null)
                player.Character.DiscoveredSecrets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            return player.Character.DiscoveredSecrets.Contains(secretId);
        }

        private void GrantSecretDiscovery(PlayerState player, SecretPassageDef sp)
        {
            if (player.Character.DiscoveredSecrets == null)
                player.Character.DiscoveredSecrets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            player.Character.DiscoveredSecrets.Add(sp.Id);
            // Share discovery with online party members on the same tile
            if (!string.IsNullOrWhiteSpace(player.PartyId))
            {
                foreach (var m in PartyMembers(player))
                {
                    if (m.Online && SameMap(player, m) && m.Character.X == player.Character.X && m.Character.Y == player.Character.Y)
                    {
                        if (m.Character.DiscoveredSecrets == null)
                            m.Character.DiscoveredSecrets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        m.Character.DiscoveredSecrets.Add(sp.Id);
                    }
                }
            }
        }

        private bool TryTraverseSecretPassage(CommandResult result, PlayerState player, Direction dir)
        {
            var mapId = CurrentMapId(player);
            var sp = FindSecretPassage(mapId, player.Character.X, player.Character.Y, dir);
            if (sp == null || !HasDiscoveredSecret(player, sp.Id)) return false;

            var lang = Lang(player);
            if (sp.Classes != null && sp.Classes.Count > 0 &&
                !sp.Classes.Any(c => string.Equals(c, player.Character.ClassId, StringComparison.OrdinalIgnoreCase)))
            {
                result.Add(player.Name, Loc.IsChinese(lang)
                    ? $"這條 {sp.Zh} 太過狹窄，僅限特定職業通行。"
                    : $"This {sp.En} can only be traversed by: {string.Join(", ", sp.Classes)}.");
                result.Ok = false;
                return true;
            }

            if (!string.IsNullOrWhiteSpace(sp.KeyItemId) &&
                !player.Character.Inventory.Any(i => string.Equals(i.ShortId, sp.KeyItemId, StringComparison.OrdinalIgnoreCase)))
            {
                result.Add(player.Name, Loc.F(lang, "error.needKey", sp.KeyItemId));
                result.Ok = false;
                return true;
            }

            player.Character.Facing = dir;
            player.Character.X = sp.DestX;
            player.Character.Y = sp.DestY;
            Reveal(player);
            result.Add(player.Name, Loc.IsChinese(lang)
                ? $"你穿過了{sp.Zh}，來到 ({sp.DestX},{sp.DestY})。"
                : $"You slip through the {sp.En} to ({sp.DestX},{sp.DestY}).");
            return true;
        }

        private void HandleSearchOrWallInteract(CommandResult result, PlayerState player, string argument)
        {
            var lang = Lang(player);
            var now = _state.Clock.NowMs;
            var raw = (argument ?? "").Trim();
            var isInteract = raw.StartsWith("push", StringComparison.OrdinalIgnoreCase) ||
                             raw.StartsWith("pull", StringComparison.OrdinalIgnoreCase) ||
                             raw.StartsWith("touch", StringComparison.OrdinalIgnoreCase);

            if (!isInteract && _searchCooldowns.TryGetValue(player.Name, out var readyAt) && now < readyAt)
            {
                result.Add(player.Name, Loc.IsChinese(lang) ? "你才剛搜索過四周，請稍候再試。" : "You just searched this area; wait a moment.");
                result.Ok = false;
                return;
            }

            if (!isInteract) _searchCooldowns[player.Name] = now + 2000;

            var mapId = CurrentMapId(player);
            var dirsToCheck = new List<Direction>();
            if (!isInteract && Directions.TryParse(raw, out var explicitDir))
            {
                dirsToCheck.Add(explicitDir);
            }
            else
            {
                dirsToCheck.Add(player.Character.Facing);
                foreach (var d in new[] { Direction.North, Direction.South, Direction.East, Direction.West })
                {
                    if (!dirsToCheck.Contains(d)) dirsToCheck.Add(d);
                }
            }

            foreach (var d in dirsToCheck)
            {
                var sp = FindSecretPassage(mapId, player.Character.X, player.Character.Y, d);
                if (sp == null) continue;
                var verb = raw.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.ToLowerInvariant() ?? "search";
                var matchedTrigger = isInteract && string.Equals(sp.TriggerAction, verb, StringComparison.OrdinalIgnoreCase);
                if (matchedTrigger || !isInteract)
                {
                    GrantSecretDiscovery(player, sp);
                    var dName = Loc.DirectionName(lang, d);
                    var spName = Loc.IsChinese(lang) ? sp.Zh : sp.En;
                    result.Add(player.Name, ColorMarkup.Wrap("positive", Loc.IsChinese(lang)
                        ? $"你在{dName}側牆壁發現了秘密通道：{spName}！現在可以往{dName}通行。"
                        : $"You discover a secret passage on the {dName} wall: {spName}! You can now move {dName}."));
                    return;
                }
            }

            result.Add(player.Name, Loc.IsChinese(lang)
                ? "你仔細檢查了牆面，但沒有發現任何機關或暗門。"
                : "You inspect the walls carefully, but find no hidden passages.");
        }

        private static int HashWall(string mapId, int x, int y, Direction dir)
        {
            unchecked
            {
                int h = 17;
                foreach (var ch in mapId ?? "") h = h * 31 + ch;
                h = h * 73856093 ^ (x * 19349663) ^ (y * 83492791) ^ ((int)dir * 265443576);
                return h;
            }
        }
    }
}
