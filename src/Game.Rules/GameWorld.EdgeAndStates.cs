using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Game.Core
{
    public sealed partial class GameWorld
    {
        // =====================================================================
        // Thin-wall edges & doors
        // =====================================================================

        private TileEdge GetCurrentEdge(PlayerState player, int x, int y, Direction dir)
        {
            if (player.Character.Area == AreaKind.Dungeon)
            {
                return Map.GetEdge(x, y, dir);
            }

            return CurrentAreaMap(player).GetEdge(x, y, dir);
        }

        private bool IsSecretEdgeDiscovered(PlayerState player, TileEdge edge)
        {
            if (edge == null || edge.Kind != EdgeKind.Secret) return false;
            if (string.IsNullOrWhiteSpace(edge.SecretId)) return false;
            return player.Character.DiscoveredSecrets.Contains(edge.SecretId);
        }

        private bool CheckEdgePassable(CommandResult result, PlayerState player, int x, int y, Direction dir, out TileEdge edge)
        {
            edge = GetCurrentEdge(player, x, y, dir);
            var nowMs = _state.Clock.NowMs;
            if (edge.TempWallExpiresAtMs > 0 && edge.TempWallExpiresAtMs <= nowMs)
            {
                edge.TempWallExpiresAtMs = 0;
            }

            if (edge.IsPassable(IsSecretEdgeDiscovered(player, edge), nowMs))
            {
                return true;
            }

            var lang = Lang(player);
            if (edge.Kind == EdgeKind.Door && edge.TempWallExpiresAtMs <= nowMs)
            {
                if (player.Character.Facing != dir)
                {
                    player.Character.Facing = dir;
                    var dn = Loc.DirectionName(lang, dir);
                    result.Add(player.Name, Loc.IsChinese(lang) ? $"你轉身面向{dn}的門。" : $"You turn to face the door to the {dn}.");
                    return false;
                }

                if (edge.DoorState == DoorState.Locked)
                {
                    result.Add(player.Name, Loc.IsChinese(lang)
                        ? $"這扇門已上鎖。輸入 'unlock door' 開鎖。"
                        : $"The door is locked. Type 'unlock door' to unlock it.");
                }
                else
                {
                    result.Add(player.Name, Loc.IsChinese(lang)
                        ? $"這扇門關著。輸入 'open door' 打開它。"
                        : $"The door is closed. Type 'open door' to open it.");
                }
                result.Ok = false;
                return false;
            }

            HandleWallTurnOrBump(result, player, dir);
            return false;
        }

        private Direction ResolveDirArg(PlayerState player, string arg)
        {
            if (!string.IsNullOrWhiteSpace(arg) && Directions.TryParse(arg.Trim(), out var parsed))
            {
                return parsed;
            }
            return player.Character.Facing;
        }

        private void HandleOpenDoor(CommandResult result, PlayerState player, string arg)
        {
            var lang = Lang(player);
            var dir = ResolveDirArg(player, arg);
            var edge = GetCurrentEdge(player, player.Character.X, player.Character.Y, dir);
            var dn = Loc.DirectionName(lang, dir);
            if (edge.Kind != EdgeKind.Door)
            {
                result.Add(player.Name, Loc.IsChinese(lang) ? $"{dn}方沒有門。" : $"There is no door to the {dn}.");
                result.Ok = false;
                return;
            }

            if (edge.DoorState == DoorState.Open)
            {
                result.Add(player.Name, Loc.IsChinese(lang) ? "那扇門已經開著。" : "That door is already open.");
                return;
            }

            if (edge.DoorState == DoorState.Locked)
            {
                result.Add(player.Name, Loc.IsChinese(lang)
                    ? "門上了鎖，需要先用 'unlock door' 解鎖。"
                    : "The door is locked. Unlock it first with 'unlock door'.");
                result.Ok = false;
                return;
            }

            edge.DoorState = DoorState.Open;
            player.Character.Facing = dir;
            result.Add(player.Name, Loc.IsChinese(lang) ? $"你打開了{dn}方的門。" : $"You open the door to the {dn}.");
            result.Add(player.Name, Loc.IsChinese(lang) ? $"{player.Name} 打開了{dn}方的門。" : $"{player.Name} opens the door to the {dn}.", MessageScope.OthersOnTile);
            result.Messages[result.Messages.Count - 1].MarkFilterable(player.Name);
        }

        private void HandleCloseDoor(CommandResult result, PlayerState player, string arg)
        {
            var lang = Lang(player);
            var dir = ResolveDirArg(player, arg);
            var edge = GetCurrentEdge(player, player.Character.X, player.Character.Y, dir);
            var dn = Loc.DirectionName(lang, dir);
            if (edge.Kind != EdgeKind.Door)
            {
                result.Add(player.Name, Loc.IsChinese(lang) ? $"{dn}方沒有門。" : $"There is no door to the {dn}.");
                result.Ok = false;
                return;
            }

            if (edge.DoorState != DoorState.Open)
            {
                result.Add(player.Name, Loc.IsChinese(lang) ? "那扇門已經關著。" : "That door is already closed.");
                return;
            }

            edge.DoorState = DoorState.Closed;
            player.Character.Facing = dir;
            result.Add(player.Name, Loc.IsChinese(lang) ? $"你關上了{dn}方的門。" : $"You close the door to the {dn}.");
            result.Add(player.Name, Loc.IsChinese(lang) ? $"{player.Name} 關上了{dn}方的門。" : $"{player.Name} closes the door to the {dn}.", MessageScope.OthersOnTile);
            result.Messages[result.Messages.Count - 1].MarkFilterable(player.Name);
        }

        private void HandleUnlockDoor(CommandResult result, PlayerState player, string arg)
        {
            var lang = Lang(player);
            var dir = ResolveDirArg(player, arg);
            var edge = GetCurrentEdge(player, player.Character.X, player.Character.Y, dir);
            var dn = Loc.DirectionName(lang, dir);
            if (edge.Kind != EdgeKind.Door)
            {
                result.Add(player.Name, Loc.IsChinese(lang) ? $"{dn}方沒有門。" : $"There is no door to the {dn}.");
                result.Ok = false;
                return;
            }

            if (edge.DoorState != DoorState.Locked)
            {
                result.Add(player.Name, Loc.IsChinese(lang) ? "那扇門沒有上鎖。" : "That door is not locked.");
                return;
            }

            if (!string.IsNullOrWhiteSpace(edge.KeyItemId))
            {
                var hasKey = player.Character.Inventory.Any(i =>
                    
                    string.Equals(i.Id, edge.KeyItemId, StringComparison.OrdinalIgnoreCase));
                if (!hasKey)
                {
                    result.Add(player.Name, Loc.IsChinese(lang)
                        ? $"你需要鑰匙 ({edge.KeyItemId}) 才能打開這扇鎖著的門。"
                        : $"You need the key ({edge.KeyItemId}) to unlock this door.");
                    result.Ok = false;
                    return;
                }
            }

            edge.DoorState = DoorState.Closed;
            player.Character.Facing = dir;
            result.Add(player.Name, Loc.IsChinese(lang) ? $"你解開了{dn}方門上的鎖。" : $"You unlock the door to the {dn}.");
        }

        // =====================================================================
        // Sight & State Perception (ZERO LEAKS)
        // =====================================================================

        public int GetSightRadius(Character ch, string sightKind)
        {
            if (string.IsNullOrWhiteSpace(sightKind) ||
                string.Equals(sightKind, SightKinds.Public, StringComparison.OrdinalIgnoreCase))
            {
                return 999;
            }

            var catalog = _state.Content.Classes ?? ClassCatalog.CreateDefault();
            var cls = catalog.Classes.FirstOrDefault(c => string.Equals(c.Id, ch.ClassId, StringComparison.OrdinalIgnoreCase));
            if (cls == null || cls.Sights == null) return 0;
            var best = 0;
            foreach (var g in cls.Sights)
            {
                if (g != null && string.Equals(g.Kind, sightKind, StringComparison.OrdinalIgnoreCase) && g.Radius > best)
                {
                    best = g.Radius;
                }
            }
            return best;
        }

        public bool CanPerceiveState(PlayerState viewer, TileStateInstance state, int distance)
        {
            if (state == null) return false;
            if (state.Revealed) return true;
            if (string.IsNullOrWhiteSpace(state.Visibility) ||
                string.Equals(state.Visibility, SightKinds.Public, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            var radius = GetSightRadius(viewer.Character, state.Visibility);
            return radius > 0 && distance <= radius;
        }

        private List<VisibleStateSnapshot> CollectVisibleStatesForTile(PlayerState viewer, int x, int y)
        {
            var list = new List<VisibleStateSnapshot>();
            var lang = Lang(viewer);
            var dist = Math.Abs(viewer.Character.X - x) + Math.Abs(viewer.Character.Y - y);

            List<TileStateInstance>? tileStates = null;
            if (viewer.Character.Area == AreaKind.Dungeon)
            {
                if (Map.InBounds(x, y)) tileStates = Map[x, y].States;
            }
            else
            {
                var am = CurrentAreaMap(viewer);
                if (am.InBounds(x, y)) tileStates = am[x, y].States;
            }

            if (tileStates != null)
            {
                foreach (var st in tileStates)
                {
                    if (!CanPerceiveState(viewer, st, dist)) continue;
                    list.Add(ToVisibleSnapshot(st, lang, ""));
                }
            }

            for (var i = 0; i < 4; i++)
            {
                var dir = (Direction)i;
                var edge = GetCurrentEdge(viewer, x, y, dir);
                if (edge.States == null || edge.States.Count == 0) continue;
                var side = dir == Direction.North ? "n" : dir == Direction.South ? "s" : dir == Direction.East ? "e" : "w";
                foreach (var st in edge.States)
                {
                    if (!CanPerceiveState(viewer, st, dist)) continue;
                    list.Add(ToVisibleSnapshot(st, lang, side));
                }
            }

            return list;
        }

        private static VisibleStateSnapshot ToVisibleSnapshot(TileStateInstance st, string lang, string side)
        {
            return new VisibleStateSnapshot
            {
                Id = st.Id,
                DefId = st.DefId,
                Name = Loc.IsChinese(lang) && !string.IsNullOrWhiteSpace(st.Zh) ? st.Zh : st.En,
                Glyph = string.IsNullOrEmpty(st.Glyph) ? "!" : st.Glyph,
                ColorKey = string.IsNullOrEmpty(st.ColorKey) ? "map.trap" : st.ColorKey,
                Hazardous = st.Hazardous,
                Disarmed = st.Disarmed,
                Side = side
            };
        }

        private bool TryLookTileOrHere(CommandResult result, PlayerState player, string argument)
        {
            var raw = (argument ?? "").Trim();
            if (string.IsNullOrEmpty(raw)) return false;

            int tx = player.Character.X;
            int ty = player.Character.Y;
            if (raw.Equals("here", StringComparison.OrdinalIgnoreCase) || raw.Equals("tile", StringComparison.OrdinalIgnoreCase))
            {
                // current tile
            }
            else if (raw.StartsWith("tile ", StringComparison.OrdinalIgnoreCase))
            {
                var dArg = raw.Substring(5).Trim();
                if (!Directions.TryParse(dArg, out var dir)) return false;
                Directions.Offset(dir, out var dx, out var dy);
                tx += dx;
                ty += dy;
            }
            else
            {
                return false;
            }

            var lang = Lang(player);
            var visible = CollectVisibleStatesForTile(player, tx, ty);
            if (visible.Count == 0)
            {
                result.Add(player.Name, Loc.IsChinese(lang)
                    ? $"此格狀態 ({tx},{ty})：沒有察覺到異常。"
                    : $"This tile ({tx},{ty}): nothing unusual detected.");
                return true;
            }

            var names = visible.Select(v =>
            {
                var sideTag = string.IsNullOrEmpty(v.Side) ? "" : $" [{v.Side}]";
                var disTag = v.Disarmed ? (Loc.IsChinese(lang) ? " (已解除)" : " (disarmed)") : "";
                return ColorMarkup.Wrap(v.ColorKey, v.Name + sideTag + disTag);
            });
            result.Add(player.Name, Loc.IsChinese(lang)
                ? $"此格狀態 ({tx},{ty})：{string.Join("、", names)}"
                : $"This tile ({tx},{ty}): {string.Join(", ", names)}");
            return true;
        }

        private void TriggerStatesOnEnter(CommandResult result, PlayerState player, int fromX, int fromY, Direction dir, int toX, int toY)
        {
            if (player.Character.Area != AreaKind.Dungeon) return;
            var lang = Lang(player);

            // 1. Edge states crossed
            var edge = Map.GetEdge(fromX, fromY, dir);
            ApplyHazardList(result, player, edge.States, lang);

            // 2. Destination tile states
            if (Map.InBounds(toX, toY))
            {
                ApplyHazardList(result, player, Map[toX, toY].States, lang);
            }
        }

        private void ApplyHazardList(CommandResult result, PlayerState player, List<TileStateInstance> states, string lang)
        {
            if (states == null || states.Count == 0) return;
            foreach (var st in states)
            {
                if (!st.Hazardous || st.Disarmed || st.Triggered) continue;
                st.Triggered = true;
                st.Revealed = true;
                var msg = Loc.IsChinese(lang) && !string.IsNullOrWhiteSpace(st.TriggerZh) ? st.TriggerZh : st.TriggerEn;
                if (!string.IsNullOrWhiteSpace(msg))
                {
                    result.Add(player.Name, ColorMarkup.Wrap("map.trap", msg));
                }
                if (st.Damage > 0)
                {
                    player.Character.Hp = Math.Max(1, player.Character.Hp - st.Damage);
                    AfterPlayerDamage(result, player, st.Damage);
                    result.Add(player.Name, Loc.IsChinese(lang)
                        ? ColorMarkup.Wrap("error", $"你受到 {st.Damage} 點機關傷害！(HP {player.Character.Hp}/{player.Character.MaxHp})")
                        : ColorMarkup.Wrap("error", $"You take {st.Damage} trap damage! (HP {player.Character.Hp}/{player.Character.MaxHp})"));
                }
            }
        }

        private void HandleDisarm(CommandResult result, PlayerState player, string arg)
        {
            var lang = Lang(player);
            if (GetSightRadius(player.Character, SightKinds.TrapSight) <= 0)
            {
                result.Add(player.Name, Loc.IsChinese(lang)
                    ? "你需要盜賊系職業或機關洞察能力才能解除陷阱。"
                    : "You need trap sight (Rogue line) to disarm traps.");
                result.Ok = false;
                return;
            }

            TileStateInstance? target = null;
            if (!string.IsNullOrWhiteSpace(arg) && Directions.TryParse(arg.Trim(), out var dir))
            {
                var edge = GetCurrentEdge(player, player.Character.X, player.Character.Y, dir);
                target = edge.States.FirstOrDefault(s => s.Disarmable && !s.Disarmed && CanPerceiveState(player, s, 0));
                if (target == null && player.Character.Area == AreaKind.Dungeon)
                {
                    Directions.Offset(dir, out var dx, out var dy);
                    var nx = player.Character.X + dx;
                    var ny = player.Character.Y + dy;
                    if (Map.InBounds(nx, ny))
                    {
                        target = Map[nx, ny].States.FirstOrDefault(s => s.Disarmable && !s.Disarmed && CanPerceiveState(player, s, 1));
                    }
                }
            }
            else
            {
                if (player.Character.Area == AreaKind.Dungeon && Map.InBounds(player.Character.X, player.Character.Y))
                {
                    target = Map[player.Character.X, player.Character.Y].States
                        .FirstOrDefault(s => s.Disarmable && !s.Disarmed && CanPerceiveState(player, s, 0));
                }
                if (target == null)
                {
                    var edge = GetCurrentEdge(player, player.Character.X, player.Character.Y, player.Character.Facing);
                    target = edge.States.FirstOrDefault(s => s.Disarmable && !s.Disarmed && CanPerceiveState(player, s, 0));
                }
            }

            if (target == null)
            {
                result.Add(player.Name, Loc.IsChinese(lang) ? "這裡沒有可解除的已察覺陷阱。" : "No perceived disarmable trap found here.");
                result.Ok = false;
                return;
            }

            target.Disarmed = true;
            target.Revealed = true;
            var tName = Loc.IsChinese(lang) && !string.IsNullOrWhiteSpace(target.Zh) ? target.Zh : target.En;
            result.Add(player.Name, Loc.IsChinese(lang)
                ? ColorMarkup.Wrap("positive", $"你熟練地解除了 {tName}！")
                : ColorMarkup.Wrap("positive", $"You deftly disarm the {tName}!"));
        }

        private void HandleMark(CommandResult result, PlayerState player, string arg)
        {
            var lang = Lang(player);
            if (string.IsNullOrWhiteSpace(player.PartyId))
            {
                result.Add(player.Name, Loc.T(lang, "error.noParty"));
                result.Ok = false;
                return;
            }

            var tx = player.Character.X;
            var ty = player.Character.Y;
            if (!string.IsNullOrWhiteSpace(arg) && Directions.TryParse(arg.Trim(), out var dir))
            {
                Directions.Offset(dir, out var dx, out var dy);
                tx += dx;
                ty += dy;
            }

            var visible = CollectVisibleStatesForTile(player, tx, ty);
            if (visible.Count == 0)
            {
                result.Add(player.Name, Loc.IsChinese(lang) ? "該位置沒有你察覺到的異常可標記。" : "Nothing perceived there to mark.");
                result.Ok = false;
                return;
            }

            var label = string.Join(", ", visible.Select(v => v.Name));
            var msgEn = $"[Party] {player.Name} marked a spot at ({tx},{ty}): {label}";
            var msgZh = $"[隊伍] {player.Name} 標記了 ({tx},{ty}) 的異狀：{label}";
            result.Add(player.Name, Loc.IsChinese(lang) ? msgZh : msgEn, MessageScope.Self);
            result.Add(player.Name, Loc.IsChinese(lang) ? msgZh : msgEn, MessageScope.Party);
        }

        // =====================================================================
        // Rare Depth-Scaled State Generator (hot-reloadable via world.json)
        // =====================================================================

        public void PopulateStatesForMap(DungeonMap map, int depth, double danger, int seed)
        {
            if (map == null) return;
            map.LevelDepth = depth;
            map.DangerRating = danger;

            // Clear existing generated states
            for (var y = 0; y < map.Height; y++)
                for (var x = 0; x < map.Width; x++)
                    map[x, y].States.Clear();
            foreach (var kv in map.Edges.All)
                kv.Value.States.Clear();

            var defs = _state.Content.World?.TileStates;
            var density = _state.Content.World?.HazardDensity ?? new HazardDensityConfig();
            if (defs == null || defs.Count == 0) return;

            var tileHazards = defs.Where(d => d.Hazardous && d.Placement == "tile" && depth >= d.MinDepth).ToList();
            var edgeHazards = defs.Where(d => d.Hazardous && d.Placement == "edge" && depth >= d.MinDepth).ToList();
            var tileFlavours = defs.Where(d => !d.Hazardous && d.Placement == "tile" && depth >= d.MinDepth).ToList();
            var edgeFlavours = defs.Where(d => !d.Hazardous && d.Placement == "edge" && depth >= d.MinDepth).ToList();

            var hazardRate = density.HazardRateFor(depth, danger);
            var edgeHazardRate = hazardRate * density.EdgeHazardRatio;
            var flavourRate = density.FlavourBaseRate;
            var rng = new Random(seed ^ (depth * 7919));
            var seq = 1;

            for (var y = 0; y < map.Height; y++)
            {
                for (var x = 0; x < map.Width; x++)
                {
                    if (!map[x, y].Walkable) continue;
                    if (x == map.StartX && y == map.StartY) continue;

                    if (hazardRate > 0 && tileHazards.Count > 0 && rng.NextDouble() < hazardRate)
                    {
                        var def = PickWeighted(rng, tileHazards);
                        map[x, y].States.Add(InstantiateState(def, depth, danger, density.SeverityPerDepth, "st-" + (seq++), ""));
                    }
                    else if (flavourRate > 0 && tileFlavours.Count > 0 && rng.NextDouble() < flavourRate)
                    {
                        var def = PickWeighted(rng, tileFlavours);
                        map[x, y].States.Add(InstantiateState(def, depth, danger, density.SeverityPerDepth, "fl-" + (seq++), ""));
                    }

                    // Check East and South edges once each so every shared edge is rolled once
                    foreach (var dir in new[] { Direction.East, Direction.South })
                    {
                        var edge = map.GetEdge(x, y, dir);
                        if (edge.Kind != EdgeKind.Open && edge.Kind != EdgeKind.Door) continue;
                        if (edgeHazardRate > 0 && edgeHazards.Count > 0 && rng.NextDouble() < edgeHazardRate)
                        {
                            var def = PickWeighted(rng, edgeHazards);
                            edge.States.Add(InstantiateState(def, depth, danger, density.SeverityPerDepth, "es-" + (seq++), ""));
                        }
                        else if (flavourRate * 0.4 > 0 && edgeFlavours.Count > 0 && rng.NextDouble() < flavourRate * 0.4)
                        {
                            var def = PickWeighted(rng, edgeFlavours);
                            edge.States.Add(InstantiateState(def, depth, danger, density.SeverityPerDepth, "ef-" + (seq++), ""));
                        }
                    }
                }
            }
        }

        private static TileStateDef PickWeighted(Random rng, List<TileStateDef> list)
        {
            var total = list.Sum(d => Math.Max(0.01, d.Weight));
            var roll = rng.NextDouble() * total;
            var acc = 0.0;
            foreach (var d in list)
            {
                acc += Math.Max(0.01, d.Weight);
                if (roll <= acc) return d;
            }
            return list[list.Count - 1];
        }

        private static TileStateInstance InstantiateState(TileStateDef def, int depth, double danger, double sevPerDepth, string id, string side)
        {
            var mul = 1.0 + Math.Max(0, depth - 1) * sevPerDepth * Math.Max(0.5, danger);
            var dmg = def.BaseDamage > 0 ? Math.Max(1, (int)Math.Round(def.BaseDamage * mul)) : 0;
            return new TileStateInstance
            {
                Id = id,
                DefId = def.Id,
                Hazardous = def.Hazardous,
                Visibility = string.IsNullOrWhiteSpace(def.Visibility) ? SightKinds.Public : def.Visibility,
                En = def.En,
                Zh = def.Zh,
                TriggerEn = def.TriggerEn,
                TriggerZh = def.TriggerZh,
                Glyph = string.IsNullOrEmpty(def.Glyph) ? "!" : def.Glyph,
                ColorKey = string.IsNullOrEmpty(def.ColorKey) ? "map.trap" : def.ColorKey,
                Damage = dmg,
                ApplyStatus = def.ApplyStatus ?? "",
                Disarmable = def.Disarmable,
                Side = side
            };
        }

        // =====================================================================
        // Pure-ASCII ANSI-Coloured Telnet Map (map & map full)
        // =====================================================================

        private void HandleAsciiMap(CommandResult result, PlayerState player, string arg)
        {
            var full = string.Equals((arg ?? "").Trim(), "full", StringComparison.OrdinalIgnoreCase);
            result.Add(player.Name, RenderAsciiMap(player, full));
        }

        public string RenderAsciiMap(PlayerState player, bool full)
        {
            var lang = Lang(player);
            var isDungeon = player.Character.Area == AreaKind.Dungeon;
            int width = isDungeon ? Map.Width : CurrentAreaMap(player).Width;
            int height = isDungeon ? Map.Height : CurrentAreaMap(player).Height;
            var mapId = CurrentMapId(player);

            int minX, maxX, minY, maxY;
            if (full)
            {
                minX = width; maxX = -1; minY = height; maxY = -1;
                for (var y = 0; y < height; y++)
                {
                    for (var x = 0; x < width; x++)
                    {
                        var walkable = isDungeon ? Map.Walkable(x, y) : CurrentAreaMap(player).Walkable(x, y);
                        if (!walkable) continue;
                        if (HasExplored(player, mapId, x, y) || (x == player.Character.X && y == player.Character.Y))
                        {
                            if (x < minX) minX = x;
                            if (x > maxX) maxX = x;
                            if (y < minY) minY = y;
                            if (y > maxY) maxY = y;
                        }
                    }
                }
                if (maxX < minX) { minX = player.Character.X; maxX = player.Character.X; minY = player.Character.Y; maxY = player.Character.Y; }
            }
            else
            {
                minX = Math.Max(0, player.Character.X - 4);
                maxX = Math.Min(width - 1, player.Character.X + 4);
                minY = Math.Max(0, player.Character.Y - 3);
                maxY = Math.Min(height - 1, player.Character.Y + 3);
            }

            var sb = new StringBuilder();
            var title = $"[Minimap {mapId}]" + (isDungeon
                ? (Loc.IsChinese(lang) ? $" (深度 {Map.LevelDepth})" : $" (Depth {Map.LevelDepth})")
                : "");
            sb.AppendLine(ColorMarkup.Wrap("title", title));

            bool TileShown(int x, int y)
            {
                if (x < 0 || y < 0 || x >= width || y >= height) return false;
                var w = isDungeon ? Map.Walkable(x, y) : CurrentAreaMap(player).Walkable(x, y);
                if (!w) return false;
                return HasExplored(player, mapId, x, y) || (x == player.Character.X && y == player.Character.Y);
            }

            string HEdge(int x, int y, Direction dir)
            {
                var edge = GetCurrentEdge(player, x, y, dir);
                var code = edge.SnapshotCode(IsSecretEdgeDiscovered(player, edge), _state.Clock.NowMs);
                switch (code)
                {
                    case "open": return "   ";
                    case "door-open": return ColorMarkup.Wrap("map.door", " : ");
                    case "door-closed": return ColorMarkup.Wrap("map.door", " = ");
                    case "door-locked": return ColorMarkup.Wrap("map.door", " # ");
                    default: return ColorMarkup.Wrap("map.wall", "---");
                }
            }

            string VEdge(int x, int y, Direction dir)
            {
                var edge = GetCurrentEdge(player, x, y, dir);
                var code = edge.SnapshotCode(IsSecretEdgeDiscovered(player, edge), _state.Clock.NowMs);
                switch (code)
                {
                    case "open": return " ";
                    case "door-open": return ColorMarkup.Wrap("map.door", ":");
                    case "door-closed": return ColorMarkup.Wrap("map.door", "=");
                    case "door-locked": return ColorMarkup.Wrap("map.door", "#");
                    default: return ColorMarkup.Wrap("map.wall", "|");
                }
            }

            string CellBody(int x, int y)
            {
                if (!TileShown(x, y)) return "   ";

                // Self
                if (x == player.Character.X && y == player.Character.Y)
                {
                    var arrow = player.Character.Facing == Direction.North ? "^"
                        : player.Character.Facing == Direction.South ? "v"
                        : player.Character.Facing == Direction.East ? ">" : "<";
                    return " " + ColorMarkup.Wrap("map.self", arrow) + " ";
                }

                var nowMs = _state.Clock.NowMs;
                var foggy = isDungeon && Map[x, y].TileEffects.Any(e => e != null && e.ExpiresAtMs > nowMs && string.Equals(e.SkillId, "fog", StringComparison.OrdinalIgnoreCase));

                CountPlayersOnTile(player, x, y, out var pCount, out var partyCount);
                var totalPlayers = pCount + partyCount;
                var canMon = !isDungeon || IsMapRevealEnabled(mapId) || CanSenseDynamicOnTile(player, x, y, "monster", out _);
                var canPl = !isDungeon || IsMapRevealEnabled(mapId) || CanSenseDynamicOnTile(player, x, y, "player", out _);
                var mCount = isDungeon && !foggy && canMon ? Map[x, y].Monsters.Count(m => !string.Equals(m.Kind, "npc", StringComparison.OrdinalIgnoreCase)) : 0;
                var nCount = isDungeon && !foggy && IsMapRevealEnabled(mapId) ? Map[x, y].Npcs.Count : 0;
                if (!canPl) totalPlayers = partyCount;
                if (!isDungeon)
                {
                    nCount = AreaNpcsAt(mapId, x, y).Count;
                    mCount = AreaMonstersAt(mapId, x, y).Count;
                }

                var totalOcc = totalPlayers + mCount + nCount;
                if (nCount > 0 && mCount == 0)
                {
                    return " " + ColorMarkup.Wrap("map.npc", "N") + " ";
                }

                if (totalOcc > 1)
                {
                    var d = totalOcc > 9 ? "+" : totalOcc.ToString();
                    var col = mCount > 0 ? "map.monster" : totalPlayers > 0 ? "map.player" : "map.npc";
                    return " " + ColorMarkup.Wrap(col, d) + " ";
                }

                if (totalPlayers == 1)
                {
                    return " " + ColorMarkup.Wrap("map.player", "@") + " ";
                }

                if (mCount >= 1 && !isDungeon)
                {
                    return " " + ColorMarkup.Wrap("map.monster", "!") + " ";
                }

                if (mCount == 1 && isDungeon)
                {
                    var mon = Map[x, y].Monsters.First(m => !string.Equals(m.Kind, "npc", StringComparison.OrdinalIgnoreCase));
                    var ch = !string.IsNullOrEmpty(mon.Name) && char.IsLetter(mon.Name[0]) ? char.ToLowerInvariant(mon.Name[0]) : 'm';
                    return " " + ColorMarkup.Wrap("map.monster", ch.ToString()) + " ";
                }

                if (nCount == 1)
                {
                    return " " + ColorMarkup.Wrap("map.npc", "N") + " ";
                }

                // Visible states (strictly filtered by sight!)
                var visStates = CollectVisibleStatesForTile(player, x, y);
                var hazardState = visStates.FirstOrDefault(s => s.Hazardous && !s.Disarmed);
                if (hazardState != null)
                {
                    return " " + ColorMarkup.Wrap(hazardState.ColorKey, hazardState.Glyph.Substring(0, 1)) + " ";
                }

                if (isDungeon)
                {
                    var dt = Map[x, y];
                    var canChest = IsMapRevealEnabled(mapId) || CanSenseDynamicOnTile(player, x, y, "chest", out _);
                    if (canChest && dt.HasUnopenedChest) return " " + ColorMarkup.Wrap("map.chest", "C") + " ";
                    if (dt.Kind == TileKind.Exit || dt.Kind == TileKind.Start) return " " + ColorMarkup.Wrap("map.stairs", "S") + " ";
                    var eff = dt.TileEffects.FirstOrDefault(e => e != null && e.ExpiresAtMs > nowMs);
                    if (eff != null)
                    {
                        var sdef = EffectCatalog.SpatialSkills.Find(eff.SkillId);
                        var g = (sdef != null && !string.IsNullOrEmpty(sdef.MapGlyph) && sdef.MapGlyph[0] < 128) ? sdef.MapGlyph[0].ToString() : "*";
                        return " " + ColorMarkup.Wrap("map.effect", g) + " ";
                    }
                }
                else
                {
                    if (AreaChestsAt(mapId, x, y).Count > 0) return " " + ColorMarkup.Wrap("map.chest", "C") + " ";
                    var at = CurrentAreaMap(player)[x, y];
                    if (at.Kind == AreaTileKind.Gate) return " " + ColorMarkup.Wrap("map.stairs", "S") + " ";
                }

                var flavour = visStates.FirstOrDefault();
                if (flavour != null)
                {
                    return " " + ColorMarkup.Wrap(flavour.ColorKey, flavour.Glyph.Substring(0, 1)) + " ";
                }

                return "   ";
            }

            var plus = ColorMarkup.Wrap("map.wall", "+");
            for (var y = minY; y <= maxY; y++)
            {
                // Top border of row y
                for (var x = minX; x <= maxX; x++)
                {
                    var showHere = TileShown(x, y);
                    var showNorth = TileShown(x, y - 1);
                    sb.Append((showHere || showNorth || TileShown(x - 1, y) || TileShown(x - 1, y - 1)) ? plus : " ");
                    if (showHere) sb.Append(HEdge(x, y, Direction.North));
                    else if (showNorth) sb.Append(HEdge(x, y - 1, Direction.South));
                    else sb.Append("   ");
                }
                sb.AppendLine((TileShown(maxX, y) || TileShown(maxX, y - 1)) ? plus : " ");

                // Interior of row y
                for (var x = minX; x <= maxX; x++)
                {
                    var showHere = TileShown(x, y);
                    var showWest = TileShown(x - 1, y);
                    if (showHere) sb.Append(VEdge(x, y, Direction.West));
                    else if (showWest) sb.Append(VEdge(x - 1, y, Direction.East));
                    else sb.Append(" ");
                    sb.Append(CellBody(x, y));
                }
                sb.AppendLine(TileShown(maxX, y) ? VEdge(maxX, y, Direction.East) : " ");
            }

            // Bottom border of maxY
            for (var x = minX; x <= maxX; x++)
            {
                var showHere = TileShown(x, maxY);
                sb.Append((showHere || TileShown(x - 1, maxY)) ? plus : " ");
                sb.Append(showHere ? HEdge(x, maxY, Direction.South) : "   ");
            }
            sb.AppendLine(TileShown(maxX, maxY) ? plus : " ");

            var legend = Loc.IsChinese(lang)
                ? "圖例: > < ^ v 自己  @ 玩家  a-z 怪物  N NPC  C 寶箱  S 出入口  2-9 多人  : 開門  = 關門  # 鎖門" + (isDungeon ? "" : "  Ssquare")
                : "Legend: > < ^ v self  @ player  a-z monster  N NPC  C chest  S stairs  2-9 multi  : open  = closed  # locked" + (isDungeon ? "" : "  Ssquare");
            sb.Append(ColorMarkup.Wrap("dim", legend));
            var details = new List<string>();
            for (var y = minY; y <= maxY; y++)
            {
                for (var x = minX; x <= maxX; x++)
                {
                    if (!TileShown(x, y)) continue;
                    var detail = MapEntitiesLine(player, x, y, lang);
                    if (detail.Length > 0) details.Add(detail);
                }
            }

            if (details.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine(Loc.T(lang, "map.entities"));
                sb.Append(string.Join(Environment.NewLine, details));
            }

            return sb.ToString();
        }
    }
}
