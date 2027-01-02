using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Game.Core
{
    public sealed partial class GameWorld
    {
        private const int CurrentTownGridVersion = 1;
        private const int TownSightRange = 3;

        internal TownGridData TownGrid => _state.TownGrid;

        /// <summary>Rebuilds the town outdoor grid and all building interior maps from content.</summary>
        private void ApplyTownGridUnlocked(TownGridData? gridData)
        {
            var data = (gridData != null && gridData.Rows != null && gridData.Rows.Count > 0)
                ? gridData
                : TownGridData.CreateDefault();
            var town = AreaMap.BuildTownAndInteriors(data, out var interiors);
            _state.TownGrid = data;
            _state.Town = town;
            _state.TownInteriors = interiors;
            _state.Arena = interiors.TryGetValue(MapIds.Arena, out var arena) ? arena : AreaMap.CreateArena();

            // Keep every online town player on a valid walkable tile (never trap anyone).
            foreach (var p in _state.Players.Values)
            {
                if (p.Character.Area == AreaKind.Town)
                {
                    EnsureValidTownPosition(p.Character);
                }
            }
        }

        /// <summary>
        /// Migrates old saves from the abstract 9x7 town to the 24x24 grid + interior grids,
        /// and ensures no player is ever stuck on an unwalkable tile.
        /// </summary>
        internal void EnsureValidTownPosition(Character c)
        {
            if (c.Area != AreaKind.Town) return;

            var grid = TownGrid;
            var impliedRoom = ImpliedTownRoomAt(c.TownMapId, c.X, c.Y);
            if (c.TownGridVersion < CurrentTownGridVersion || string.IsNullOrWhiteSpace(c.TownMapId) || impliedRoom != c.TownRoom)
            {
                var lm = grid.FindLandmarkByTownRoom(c.TownRoom);
                if (lm != null)
                {
                    c.TownMapId = lm.MapId;
                    c.X = lm.X;
                    c.Y = lm.Y;
                }
                else
                {
                    c.TownMapId = MapIds.Town;
                    c.X = _state.Town.StartX;
                    c.Y = _state.Town.StartY;
                }
                c.TownGridVersion = CurrentTownGridVersion;
            }

            var map = _state.GetAreaMap(c.TownMapId) ?? _state.Town;
            c.TownMapId = map.Id;
            if (!map.Walkable(c.X, c.Y))
            {
                map.NearestWalkable(c.X, c.Y, out var bx, out var by);
                c.X = bx;
                c.Y = by;
            }

            SyncTownRoomFromPosition(c);
            c.MapId = c.TownMapId;
        }

        /// <summary>Keeps Character.TownRoom synced with the current town tile / interior.</summary>
        private TownRoom ImpliedTownRoomAt(string? mapId, int x, int y)
        {
            var id = string.IsNullOrWhiteSpace(mapId) ? MapIds.Town : mapId;
            var interior = TownGrid.FindInteriorByMapId(id);
            if (interior != null) return TownGridData.ParseTownRoom(interior.TownRoom);
            var map = _state.Town;
            if (map.InBounds(x, y))
            {
                var tile = map[x, y];
                if (!string.IsNullOrWhiteSpace(tile.LandmarkId) &&
                    TownGrid.Landmarks.TryGetValue(tile.LandmarkId, out var lm))
                {
                    return TownGridData.ParseTownRoom(lm.TownRoom);
                }
            }
            return TownRoom.Square;
        }

        internal void SyncTownRoomFromPosition(Character c)
        {
            if (c.Area != AreaKind.Town) return;
            var mapId = string.IsNullOrWhiteSpace(c.TownMapId) ? MapIds.Town : c.TownMapId;
            var interior = TownGrid.FindInteriorByMapId(mapId);
            if (interior != null)
            {
                c.TownRoom = TownGridData.ParseTownRoom(interior.TownRoom);
                return;
            }

            var map = _state.Town;
            if (map.InBounds(c.X, c.Y))
            {
                var tile = map[c.X, c.Y];
                if (!string.IsNullOrWhiteSpace(tile.LandmarkId) &&
                    TownGrid.Landmarks.TryGetValue(tile.LandmarkId, out var lm))
                {
                    c.TownRoom = TownGridData.ParseTownRoom(lm.TownRoom);
                    return;
                }
            }

            c.TownRoom = TownRoom.Square;
        }

        /// <summary>Places a character at a named town landmark (used by recall, respawn, tests, migration).</summary>
        internal void PlaceAtTownLandmark(Character c, TownRoom room)
        {
            c.Area = AreaKind.Town;
            c.TownRoom = room;
            c.TownGridVersion = CurrentTownGridVersion;
            var lm = TownGrid.FindLandmarkByTownRoom(room);
            if (lm != null)
            {
                c.TownMapId = lm.MapId;
                c.X = lm.X;
                c.Y = lm.Y;
            }
            else
            {
                c.TownMapId = MapIds.Town;
                c.X = _state.Town.StartX;
                c.Y = _state.Town.StartY;
            }
            c.MapId = c.TownMapId;
            c.BuildingEntrance = null;
            c.BuildingEnteredFrom = null;
            c.BuildingHistory?.Clear();
        }

        /// <summary>Remaps legacy 9x7 town placement coordinates to their new grid/interior home tiles.</summary>
        private void RemapLegacyPlacementUnlocked(NpcPlacement placement)
        {
            if (placement == null) return;
            var grid = TownGrid;
            // First check explicit interior NPC home definitions
            foreach (var it in grid.Interiors.Values)
            {
                if (it.NpcHomes == null) continue;
                var home = it.NpcHomes.FirstOrDefault(h =>
                    string.Equals(h.PlacementId, placement.Id, StringComparison.OrdinalIgnoreCase));
                if (home != null)
                {
                    placement.MapId = it.MapId;
                    placement.X = home.X;
                    placement.Y = home.Y;
                    return;
                }
            }

            // If placement is on "town" with legacy 9x7 coordinates that aren't valid on the 24x24 grid, remap by old room
            if (string.Equals(placement.MapId, MapIds.Town, StringComparison.OrdinalIgnoreCase))
            {
                if (TryLegacyTownRoom(placement.X, placement.Y, out var oldRoom))
                {
                    var lm = grid.FindLandmarkByTownRoom(oldRoom);
                    if (lm != null)
                    {
                        placement.MapId = lm.MapId;
                        placement.X = lm.X;
                        placement.Y = lm.Y;
                    }
                }
            }
        }

        private static bool TryLegacyTownRoom(int x, int y, out TownRoom room)
        {
            if (x == 1 && y == 3) { room = TownRoom.Square; return true; }
            if (x == 1 && y == 1) { room = TownRoom.Tavern; return true; }
            if (x == 5 && y == 3) { room = TownRoom.DungeonGate; return true; }
            if (x == 3 && y == 3) { room = TownRoom.Hall; return true; }
            if (x == 5 && y == 4) { room = TownRoom.Tower; return true; }
            if (x == 1 && y == 4) { room = TownRoom.Alley; return true; }
            if (x == 3 && y == 1) { room = TownRoom.Temple; return true; }
            if (x == 3 && y == 4) { room = TownRoom.Lodge; return true; }
            if (x == 5 && y == 1) { room = TownRoom.Stage; return true; }
            room = TownRoom.Square;
            return false;
        }

        /// <summary>Returns all exits from the player's current town tile, derived directly from the grid.</summary>
        internal List<(string Dir, string Label)> TownExitsAt(PlayerState player)
        {
            var c = player.Character;
            var lang = Lang(player);
            var zh = Loc.IsChinese(lang);
            var map = CurrentAreaMap(player);
            var exits = new List<(string Dir, string Label)>();
            if (!map.InBounds(c.X, c.Y)) return exits;

            for (var i = 0; i < 4; i++)
            {
                var dir = (Direction)i;
                var token = Directions.ToGlyph(dir).ToLowerInvariant();
                if (map.TryGetPortal(c.X, c.Y, dir, out var portal) && portal != null)
                {
                    var label = zh ? portal.ZhName : portal.Name;
                    exits.Add((token, label));
                    continue;
                }

                var edge = map.GetEdge(c.X, c.Y, dir);
                if (edge.Kind == EdgeKind.Wall) continue;
                Directions.Offset(dir, out var dx, out var dy);
                var nx = c.X + dx;
                var ny = c.Y + dy;
                if (!map.Walkable(nx, ny)) continue;

                var nextTile = map[nx, ny];
                var destLabel = "";
                if (!string.IsNullOrWhiteSpace(nextTile.LandmarkId) &&
                    TownGrid.Landmarks.TryGetValue(nextTile.LandmarkId, out var lm))
                {
                    destLabel = zh ? lm.ZhName : lm.Name;
                }
                else if (!string.IsNullOrWhiteSpace(nextTile.ObjectName))
                {
                    destLabel = zh ? nextTile.ObjectZhName : nextTile.ObjectName;
                }
                exits.Add((token, destLabel));
            }

            if (IsTownDungeonStairs(c))
            {
                exits.Add(("d", zh ? "地城" : "dungeon"));
            }

            return exits;
        }

        internal bool IsTownDungeonStairs(Character c)
        {
            if (c.Area != AreaKind.Town) return false;
            var map = _state.GetAreaMap(c.TownMapId) ?? _state.Town;
            if (!string.Equals(map.Id, MapIds.Town, StringComparison.OrdinalIgnoreCase)) return false;
            if (!map.InBounds(c.X, c.Y)) return false;
            return map[c.X, c.Y].Kind == AreaTileKind.Gate || map[c.X, c.Y].Kind == AreaTileKind.Stairs;
        }

        /// <summary>Formats the town exits line using the real grid exits.</summary>
        private string FormatTownGridExits(PlayerState player)
        {
            var lang = Lang(player);
            var zh = Loc.IsChinese(lang);
            var exits = TownExitsAt(player);
            if (exits.Count == 0) return zh ? "無" : "none";
            var sep = zh ? "、" : ", ";
            return string.Join(sep, exits.Select(e =>
            {
                var dirName = Directions.TryParse(e.Dir, out var dEnum) ? Loc.DirectionName(lang, dEnum) : (e.Dir == "d" ? (zh ? "下" : "down") : (e.Dir == "u" ? (zh ? "上" : "up") : e.Dir));
                if (string.IsNullOrWhiteSpace(e.Label)) return dirName;
                return zh ? $"{dirName}（{e.Label}）" : $"{dirName} ({e.Label})";
            }));
        }

        /// <summary>Moves one tile on the town grid (or steps through a door portal into/out of a building).</summary>
        private void MoveTownGrid(CommandResult result, PlayerState player, int dx, int dy, Direction facing, bool updateFacing)
        {
            var c = player.Character;
            var lang = Lang(player);
            var zh = Loc.IsChinese(lang);
            var map = CurrentAreaMap(player);

            if (updateFacing) c.Facing = facing;

            // Orthogonal move: check portal door first
            if (Math.Abs(dx) + Math.Abs(dy) == 1)
            {
                if (map.TryGetPortal(c.X, c.Y, facing, out var portal) && portal != null)
                {
                    EnterTownPortal(result, player, portal);
                    return;
                }

                var edge = map.GetEdge(c.X, c.Y, facing);
                var nx = c.X + dx;
                var ny = c.Y + dy;
                if (edge.Kind == EdgeKind.Wall || !map.Walkable(nx, ny))
                {
                    BumpTownWall(result, player, facing);
                    return;
                }

                MoveTownStep(result, player, map.Id, nx, ny, facing);
                return;
            }

            // Diagonal move (ne/nw/se/sw): must not cut through wall corners
            if (Math.Abs(dx) == 1 && Math.Abs(dy) == 1)
            {
                var nx = c.X + dx;
                var ny = c.Y + dy;
                var dirH = dx > 0 ? Direction.East : Direction.West;
                var dirV = dy > 0 ? Direction.South : Direction.North;
                var canH = map.GetEdge(c.X, c.Y, dirH).Kind != EdgeKind.Wall && map.Walkable(c.X + dx, c.Y);
                var canV = map.GetEdge(c.X, c.Y, dirV).Kind != EdgeKind.Wall && map.Walkable(c.X, c.Y + dy);
                if (!map.Walkable(nx, ny) || (!canH && !canV))
                {
                    BumpTownWall(result, player, dirV);
                    return;
                }

                c.Facing = dirV;
                MoveTownStep(result, player, map.Id, nx, ny, dirV);
                return;
            }

            result.Add(player.Name, Loc.T(lang, "error.noTownExit"));
            result.Ok = false;
        }

        private void BumpTownWall(CommandResult result, PlayerState player, Direction dir)
        {
            player.BumpSerial++;
            var lang = Lang(player);
            result.Add(player.Name, Loc.IsChinese(lang)
                ? $"你撞到了{Loc.DirectionName(lang, dir)}邊的牆壁。"
                : $"You bump into a wall to the {Loc.DirectionName(lang, dir)}.");
            result.Ok = false;
        }

        private void EnterTownPortal(CommandResult result, PlayerState player, DoorPortal portal)
        {
            var members = PartyMembers(player).Where(p => p.Online && SamePlace(p, player)).ToList();
            if (!members.Contains(player)) members.Insert(0, player);

            var destMap = _state.GetAreaMap(portal.TargetMapId) ?? _state.Town;
            var lang = Lang(player);
            var zh = Loc.IsChinese(lang);

            foreach (var m in members)
            {
                m.Character.Area = AreaKind.Town;
                m.Character.TownMapId = destMap.Id;
                m.Character.MapId = destMap.Id;
                m.Character.X = portal.TargetX;
                m.Character.Y = portal.TargetY;
                m.Character.Facing = portal.TargetFacing;
                m.Character.TownGridVersion = CurrentTownGridVersion;
                SyncTownRoomFromPosition(m.Character);
                if (portal.IsExit)
                {
                    m.Character.BuildingEntrance = null;
                    m.Character.BuildingEnteredFrom = null;
                    m.Character.BuildingHistory?.Clear();
                }
                Reveal(m);
            }

            var placeName = zh ? destMap.ZhName : destMap.Name;
            foreach (var m in members)
            {
                var mZh = Loc.IsChinese(Lang(m));
                if (portal.IsExit)
                {
                    result.Add(m.Name, mZh ? "你推開門走回街道。" : "You step back out onto the street.");
                }
                else
                {
                    result.Add(m.Name, mZh ? $"你推開門走進{destMap.ZhName}。" : $"You step through the door into {destMap.Name}.");
                }
                AppendLook(result, m);
            }
        }

        private void MoveTownStep(CommandResult result, PlayerState player, string mapId, int nx, int ny, Direction facing)
        {
            var members = PartyMembers(player).Where(p => p.Online && SamePlace(p, player)).ToList();
            if (!members.Contains(player)) members.Insert(0, player);

            // Occupancy cap check (10 players per tile)
            var currentCount = CountOnCurrentMap(player, nx, ny);
            var passingThrough = currentCount + members.Count > DungeonMap.MaxOccupantsPerTile;

            foreach (var m in members)
            {
                m.Character.X = nx;
                m.Character.Y = ny;
                m.Character.Facing = facing;
                m.Character.TownMapId = mapId;
                m.Character.MapId = mapId;
                m.PassingThrough = passingThrough;
                SyncTownRoomFromPosition(m.Character);
                Reveal(m);
            }

            foreach (var m in members)
            {
                AppendLook(result, m);
            }
        }

        /// <summary>Leaves any building interior from any tile, placing the player on the street outside facing out.</summary>
        private bool TryHandleTownGridLeave(CommandResult result, PlayerState player)
        {
            var c = player.Character;
            if (c.Area != AreaKind.Town) return false;
            var interior = TownGrid.FindInteriorByMapId(c.TownMapId);
            if (interior == null) return false;

            var portal = new DoorPortal
            {
                TargetMapId = MapIds.Town,
                TargetX = interior.OutsideX,
                TargetY = interior.OutsideY,
                TargetFacing = TownGridData.ParseDirection(interior.OutsideFacing, Direction.South),
                IsExit = true,
                Name = "Town Street",
                ZhName = "城鎮街道"
            };
            EnterTownPortal(result, player, portal);
            return true;
        }

        /// <summary>Returns the current building id when inside a town interior (null on outdoor streets).</summary>
        private string? TownGridBuildingHere(PlayerState player)
        {
            if (player.Character.Area != AreaKind.Town) return null;
            var interior = TownGrid.FindInteriorByMapId(player.Character.TownMapId);
            return interior != null && !string.IsNullOrWhiteSpace(interior.BuildingId)
                ? interior.BuildingId.ToLowerInvariant()
                : null;
        }

        /// <summary>Title and description for the player's current town tile (landmark vs generated street + sightline).</summary>
        private void GetTownTileTitleAndDescription(PlayerState player, out string title, out string description)
        {
            var c = player.Character;
            var lang = Lang(player);
            var zh = Loc.IsChinese(lang);
            var map = CurrentAreaMap(player);
            var tile = map.InBounds(c.X, c.Y) ? map[c.X, c.Y] : null;
            var interior = TownGrid.FindInteriorByMapId(map.Id);

            // Interior room
            if (interior != null)
            {
                title = zh ? interior.ZhName : interior.Name;
                var isEntrance = c.X == interior.ExitX && c.Y == interior.ExitY;
                var interiorRoom = TownGridData.ParseTownRoom(interior.TownRoom);
                if (isEntrance)
                {
                    if (interiorRoom != TownRoom.Square)
                    {
                        description = TownDescriptionLive(player, interiorRoom);
                    }
                    else
                    {
                        description = zh ? interior.ZhDescription : interior.Description;
                    }
                }
                else
                {
                    var objPart = tile != null && !string.IsNullOrWhiteSpace(tile.ObjectName)
                        ? (zh ? $"你站在{tile.ObjectZhName}旁。" : $"You stand beside the {tile.ObjectName}.")
                        : (zh ? $"你在{interior.ZhName}內。" : $"You are inside {interior.Name}.");
                    var sight = DescribeAheadSightline(player, map, c.X, c.Y, c.Facing);
                    description = string.IsNullOrEmpty(sight) ? objPart : objPart + " " + sight;
                }
                return;
            }

            // Outdoor landmark tile
            if (tile != null && !string.IsNullOrWhiteSpace(tile.LandmarkId) &&
                TownGrid.Landmarks.TryGetValue(tile.LandmarkId, out var lm))
            {
                var room = TownGridData.ParseTownRoom(lm.TownRoom);
                title = TownNameLive(player, room);
                description = TownDescriptionLive(player, room);
                return;
            }

            // General outdoor street / plaza / alley tile
            TownDistrictDef? dist = null;
            if (tile != null && !string.IsNullOrWhiteSpace(tile.District))
            {
                TownGrid.Districts.TryGetValue(tile.District, out dist);
            }
            var distName = dist != null ? (zh ? dist.ZhName : dist.Name) : (zh ? "城鎮街道" : "Town Street");
            var tileLabel = tile != null && !string.IsNullOrWhiteSpace(tile.Label)
                ? (zh ? tile.ZhLabel : tile.Label)
                : distName;
            title = $"{tileLabel} ({c.X},{c.Y})";

            var sb = new StringBuilder();
            // Short generated line from tile type, district & adjacent doors
            var adjacentDoors = new List<string>();
            for (var i = 0; i < 4; i++)
            {
                var d = (Direction)i;
                if (map.TryGetPortal(c.X, c.Y, d, out var portal) && portal != null)
                {
                    var pName = zh ? portal.ZhName : portal.Name;
                    adjacentDoors.Add(zh ? $"{Loc.DirectionName(lang, d)}側是{pName}的大門" : $"the door to {pName} lies {Loc.DirectionName(lang, d)}");
                }
            }

            if (adjacentDoors.Count > 0)
            {
                sb.Append(zh
                    ? $"{distName}的石板路上，{string.Join("、", adjacentDoors)}。"
                    : $"Along the stones of {distName}, {string.Join(" and ", adjacentDoors)}.");
            }
            else if (tile?.TileType == "plaza")
            {
                sb.Append(zh
                    ? $"你走在{distName}寬闊的石板地上，四周人聲鼎沸。"
                    : $"You cross the wide flagstones of {distName}, bustling with townsfolk.");
            }
            else if (tile?.TileType == "alley")
            {
                sb.Append(zh
                    ? $"狹窄潮濕的暗影小巷在兩側高牆之間延伸。"
                    : $"Narrow, damp flagstones wind between leaning walls along Shadow Lane.");
            }
            else
            {
                sb.Append(zh
                    ? $"你沿著{distName}的街道前行，兩旁樓房林立。"
                    : $"You walk along a cobblestone street in {distName}, flanked by timber and stone façades.");
            }

            var ahead = DescribeAheadSightline(player, map, c.X, c.Y, c.Facing);
            if (!string.IsNullOrEmpty(ahead))
            {
                sb.Append(' ').Append(ahead);
            }

            description = sb.ToString();
        }

        private RoomOverride? FindTownRoomOverride(TownRoom room)
        {
            var key = TownRoomKey(room);
            foreach (var r in Content.Rooms)
            {
                if (string.Equals(r.MapId, "town", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(r.Room, key, StringComparison.OrdinalIgnoreCase))
                {
                    return r;
                }
            }
            return null;
        }

        /// <summary>Describes the nearest landmark, door, or object visible within 3 tiles in the facing direction.</summary>
        private string DescribeAheadSightline(PlayerState player, AreaMap map, int startX, int startY, Direction dir)
        {
            var lang = Lang(player);
            var zh = Loc.IsChinese(lang);
            var dirName = Loc.DirectionName(lang, dir);
            Directions.Offset(dir, out var dx, out var dy);

            int cx = startX, cy = startY;
            for (var step = 1; step <= TownSightRange; step++)
            {
                if (map.TryGetPortal(cx, cy, dir, out var portal) && portal != null)
                {
                    var pName = zh ? portal.ZhName : portal.Name;
                    if (step == 1)
                        return zh ? $"{dirName}方緊鄰著{pName}的大門。" : $"The door to {pName} is right {dirName}.";
                    return zh ? $"{dirName}方{StepCountZh(step)}步外是{pName}的大門。" : $"The door to {pName} lies {StepCountEn(step)} {dirName}.";
                }

                var edge = map.GetEdge(cx, cy, dir);
                if (edge.Kind == EdgeKind.Wall) break;
                var nx = cx + dx;
                var ny = cy + dy;
                if (!map.Walkable(nx, ny))
                {
                    if (map.InBounds(nx, ny) && map[nx, ny].Kind == AreaTileKind.Building &&
                        !string.IsNullOrWhiteSpace(map[nx, ny].Label))
                    {
                        var bName = zh ? map[nx, ny].ZhLabel : map[nx, ny].Label;
                        return zh
                            ? $"{dirName}方{StepCountZh(step)}步外是{bName}。"
                            : $"{bName} stands {StepCountEn(step)} {dirName}.";
                    }
                    break;
                }

                var tile = map[nx, ny];
                if (!string.IsNullOrWhiteSpace(tile.LandmarkId) &&
                    TownGrid.Landmarks.TryGetValue(tile.LandmarkId, out var lm))
                {
                    var lName = zh ? lm.ZhName : lm.Name;
                    return zh
                        ? $"{dirName}方{StepCountZh(step)}步外是{lName}。"
                        : $"{lName} lies {StepCountEn(step)} {dirName}.";
                }

                if (!string.IsNullOrWhiteSpace(tile.ObjectName))
                {
                    var oName = zh ? tile.ObjectZhName : tile.ObjectName;
                    return zh
                        ? $"{dirName}方{StepCountZh(step)}步外可見{oName}。"
                        : $"{oName} stands {StepCountEn(step)} {dirName}.";
                }

                // Also check if a door opens off the side of this street tile
                for (var side = 0; side < 4; side++)
                {
                    var sDir = (Direction)side;
                    if (map.TryGetPortal(nx, ny, sDir, out var sidePortal) && sidePortal != null && !sidePortal.IsExit)
                    {
                        var spName = zh ? sidePortal.ZhName : sidePortal.Name;
                        return zh
                            ? $"{dirName}方{StepCountZh(step)}步外可見{spName}的入口。"
                            : $"The entrance to {spName} is {StepCountEn(step)} {dirName}.";
                    }
                }

                cx = nx;
                cy = ny;
            }

            return "";
        }

        private static string StepCountZh(int step) => step switch
        {
            1 => "一",
            2 => "兩",
            3 => "三",
            _ => step.ToString()
        };

        private static string StepCountEn(int step) => step switch
        {
            1 => "one step",
            2 => "two steps",
            3 => "three steps",
            _ => step + " steps"
        };

        /// <summary>Implements look &lt;dir&gt; in town up to 3 tiles, using the exact same grid &amp; visibility data as 3D.</summary>
        internal string DescribeTownLookDirection(PlayerState player, Direction dir)
        {
            var c = player.Character;
            var lang = Lang(player);
            var zh = Loc.IsChinese(lang);
            var dirName = Loc.DirectionName(lang, dir);
            var map = CurrentAreaMap(player);
            var mapId = CurrentMapId(player);
            Directions.Offset(dir, out var dx, out var dy);

            if (map.TryGetPortal(c.X, c.Y, dir, out var firstPortal) && firstPortal != null)
            {
                var pName = zh ? firstPortal.ZhName : firstPortal.Name;
                return zh
                    ? $"你朝{dirName}方望去，眼前是通往{pName}的大門。"
                    : $"Looking {dirName}, a doorway leads directly into {pName}.";
            }

            var firstEdge = map.GetEdge(c.X, c.Y, dir);
            var bx = c.X + dx;
            var by = c.Y + dy;
            if (firstEdge.Kind == EdgeKind.Wall || !map.Walkable(bx, by))
            {
                if (map.InBounds(bx, by) && map[bx, by].Kind == AreaTileKind.Building && !string.IsNullOrWhiteSpace(map[bx, by].Label))
                {
                    var bName = zh ? map[bx, by].ZhLabel : map[bx, by].Label;
                    return zh
                        ? $"你朝{dirName}方望去，眼前是{bName}的外牆。"
                        : $"Looking {dirName}, the outer wall of {bName} rises directly ahead.";
                }
                return zh
                    ? $"你朝{dirName}方望去，一面石牆擋住了視線。"
                    : $"Looking {dirName}, a solid stone wall blocks your view.";
            }

            var findings = new List<string>();
            int cx = c.X, cy = c.Y;
            for (var step = 1; step <= TownSightRange; step++)
            {
                if (map.TryGetPortal(cx, cy, dir, out var p) && p != null)
                {
                    var pName = zh ? p.ZhName : p.Name;
                    findings.Add(zh ? $"{StepCountZh(step)}步外是{pName}的門" : $"the door to {pName} ({StepCountEn(step)})");
                    break;
                }
                if (map.GetEdge(cx, cy, dir).Kind == EdgeKind.Wall)
                {
                    var wx = cx + dx;
                    var wy = cy + dy;
                    if (map.InBounds(wx, wy) && map[wx, wy].Kind == AreaTileKind.Building && !string.IsNullOrWhiteSpace(map[wx, wy].Label))
                    {
                        var bName = zh ? map[wx, wy].ZhLabel : map[wx, wy].Label;
                        findings.Add(zh ? $"{StepCountZh(step)}步外是{bName}的外牆" : $"the wall of {bName} ({StepCountEn(step)})");
                    }
                    else
                    {
                        findings.Add(zh ? $"{StepCountZh(step)}步外是一道牆" : $"a wall ({StepCountEn(step)})");
                    }
                    break;
                }

                var nx = cx + dx;
                var ny = cy + dy;
                if (!map.Walkable(nx, ny))
                {
                    if (map.InBounds(nx, ny) && map[nx, ny].Kind == AreaTileKind.Building &&
                        !string.IsNullOrWhiteSpace(map[nx, ny].Label))
                    {
                        var bName = zh ? map[nx, ny].ZhLabel : map[nx, ny].Label;
                        findings.Add(zh ? $"{StepCountZh(step)}步外是{bName}的外牆" : $"the wall of {bName} ({StepCountEn(step)})");
                    }
                    break;
                }
                var tile = map[nx, ny];

                if (!string.IsNullOrWhiteSpace(tile.LandmarkId) &&
                    TownGrid.Landmarks.TryGetValue(tile.LandmarkId, out var lm))
                {
                    findings.Add(zh ? $"{StepCountZh(step)}步外是{lm.ZhName}" : $"{lm.Name} ({StepCountEn(step)})");
                }
                else if (!string.IsNullOrWhiteSpace(tile.ObjectName))
                {
                    findings.Add(zh ? $"{StepCountZh(step)}步外有{tile.ObjectZhName}" : $"{tile.ObjectName} ({StepCountEn(step)})");
                }

                var npcs = AreaNpcsAt(mapId, nx, ny);
                if (npcs.Count > 0)
                {
                    var names = string.Join(zh ? "、" : ", ", npcs.Select(n => EntityLabel.Creature(n, lang, 1, 1)));
                    findings.Add(zh ? $"{StepCountZh(step)}步外站著{names}" : $"{names} ({StepCountEn(step)})");
                }

                var others = _state.Players.Values
                    .Where(o => o.Online && !ReferenceEquals(o, player) && SameMap(player, o) && o.Character.X == nx && o.Character.Y == ny)
                    .Select(o => EntityLabel.Player(o.Name))
                    .ToList();
                if (others.Count > 0)
                {
                    findings.Add(zh ? $"{StepCountZh(step)}步外有{string.Join("、", others)}" : $"{string.Join(", ", others)} ({StepCountEn(step)})");
                }

                cx = nx;
                cy = ny;
            }

            if (findings.Count == 0)
            {
                return zh
                    ? $"你朝{dirName}方望去，街道筆直向前延伸。"
                    : $"Looking {dirName}, the street stretches open ahead.";
            }

            return zh
                ? $"你朝{dirName}方望去：{string.Join("；", findings)}。"
                : $"Looking {dirName}: {string.Join("; ", findings)}.";
        }

        /// <summary>Cancels any active auto-walk for a player.</summary>
        private static void CancelAutoWalk(PlayerState player)
        {
            if (player.AutoWalkSteps.Count > 0 || player.AutoWalkTarget != null)
            {
                player.AutoWalkSteps.Clear();
                player.AutoWalkTarget = null;
            }
        }

        /// <summary>Handles go / walk (list destinations or start BFS auto-walk one step per tick).</summary>
        private void HandleAutoWalk(CommandResult result, PlayerState player, string argument)
        {
            var lang = Lang(player);
            var zh = Loc.IsChinese(lang);
            if (player.Character.Area != AreaKind.Town)
            {
                result.Add(player.Name, zh ? "自動尋路只能在城鎮裡使用。" : "Auto-walk is only available in town.");
                result.Ok = false;
                return;
            }

            var arg = (argument ?? "").Trim();
            if (arg.Length == 0)
            {
                var lines = TownGrid.Landmarks.Values
                    .OrderBy(l => l.Id, StringComparer.OrdinalIgnoreCase)
                    .Select(l => zh ? $"  {l.Id,-10} {l.ZhName} ({l.Name})" : $"  {l.Id,-10} {l.Name} ({l.ZhName})");
                result.Add(player.Name, (zh ? "城鎮目的地（輸入 go <地名>）：\n" : "Town destinations (use go <place>):\n") + string.Join("\n", lines));
                return;
            }

            var target = MatchTownLandmark(arg);
            if (target == null)
            {
                result.Add(player.Name, zh
                    ? $"找不到「{arg}」。輸入 go 查看所有目的地。"
                    : $"No town destination matching '{arg}'. Type 'go' to list destinations.");
                result.Ok = false;
                return;
            }

            var steps = ComputeTownAutoWalkPath(player, target);
            if (steps == null)
            {
                result.Add(player.Name, zh
                    ? $"無法規劃前往{target.ZhName}的路徑。"
                    : $"Could not find a path to {target.Name}.");
                result.Ok = false;
                return;
            }

            if (steps.Count == 0)
            {
                result.Add(player.Name, zh
                    ? $"你已經在{target.ZhName}了。"
                    : $"You are already at {target.Name}.");
                return;
            }

            player.AutoWalkSteps = steps;
            player.AutoWalkTarget = zh ? target.ZhName : target.Name;
            result.Add(player.Name, zh
                ? $"開始前往{target.ZhName}（共 {steps.Count} 步）..."
                : $"Heading to {target.Name} ({steps.Count} steps)...");
            // Execute the first step immediately so the player sees instant response.
            StepAutoWalk(result, player);
        }

        /// <summary>Matches a town landmark by exact id, prefix, or any-word match across en, zh-TW, and aliases.</summary>
        private TownLandmarkDef? MatchTownLandmark(string query)
        {
            var q = query.Trim().ToLowerInvariant();
            if (q.Length == 0) return null;

            // 1. Exact id or alias
            foreach (var lm in TownGrid.Landmarks.Values)
            {
                if (lm.Id.Equals(q, StringComparison.OrdinalIgnoreCase) ||
                    lm.Name.Equals(q, StringComparison.OrdinalIgnoreCase) ||
                    lm.ZhName.Equals(q, StringComparison.OrdinalIgnoreCase) ||
                    (lm.Aliases != null && lm.Aliases.Any(a => a.Equals(q, StringComparison.OrdinalIgnoreCase))))
                {
                    return lm;
                }
            }

            // 2. Prefix match on id, name, zhName, or any word / alias
            foreach (var lm in TownGrid.Landmarks.Values)
            {
                if (lm.Id.StartsWith(q, StringComparison.OrdinalIgnoreCase) ||
                    lm.Name.StartsWith(q, StringComparison.OrdinalIgnoreCase) ||
                    lm.ZhName.StartsWith(q, StringComparison.OrdinalIgnoreCase) ||
                    lm.Name.Split(new[] { ' ', '-', '\'' }).Any(w => w.StartsWith(q, StringComparison.OrdinalIgnoreCase)) ||
                    (lm.Aliases != null && lm.Aliases.Any(a => a.StartsWith(q, StringComparison.OrdinalIgnoreCase))))
                {
                    return lm;
                }
            }

            // 3. Substring match on zhName / name
            foreach (var lm in TownGrid.Landmarks.Values)
            {
                if (lm.ZhName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    lm.Name.Contains(q, StringComparison.OrdinalIgnoreCase))
                {
                    return lm;
                }
            }

            return null;
        }

        /// <summary>Computes shortest step sequence ("leave", "n", "s", "e", "w") from player's current town tile to landmark.</summary>
        private List<string>? ComputeTownAutoWalkPath(PlayerState player, TownLandmarkDef target)
        {
            var c = player.Character;
            var curMapId = CurrentMapId(player);
            if (string.Equals(curMapId, target.MapId, StringComparison.OrdinalIgnoreCase))
            {
                if (!string.Equals(curMapId, MapIds.Town, StringComparison.OrdinalIgnoreCase))
                {
                    // Already inside the target building
                    return new List<string>();
                }
                if (c.X == target.X && c.Y == target.Y) return new List<string>();
            }

            var steps = new List<string>();
            int startX = c.X;
            int startY = c.Y;

            // If currently inside a building, first leave to the outdoor street tile
            var curInterior = TownGrid.FindInteriorByMapId(curMapId);
            if (curInterior != null)
            {
                steps.Add("leave");
                startX = curInterior.OutsideX;
                startY = curInterior.OutsideY;
            }

            // Target outdoor coordinates
            var isBuildingTarget = !string.Equals(target.MapId, MapIds.Town, StringComparison.OrdinalIgnoreCase);
            var goalX = isBuildingTarget ? (target.OutsideX ?? target.X) : target.X;
            var goalY = isBuildingTarget ? (target.OutsideY ?? target.Y) : target.Y;

            var town = _state.Town;
            if (startX != goalX || startY != goalY)
            {
                var path = BfsTownStreet(town, startX, startY, goalX, goalY);
                if (path == null) return null;
                steps.AddRange(path);
            }

            // If target is a building, add final step through its door
            if (isBuildingTarget && !string.IsNullOrWhiteSpace(target.DoorDir))
            {
                steps.Add(target.DoorDir.Trim().ToLowerInvariant());
            }

            return steps;
        }

        private static List<string>? BfsTownStreet(AreaMap town, int sx, int sy, int gx, int gy)
        {
            var prev = new Dictionary<(int X, int Y), ((int X, int Y) From, string Dir)>();
            var q = new Queue<(int X, int Y)>();
            var start = (sx, sy);
            var goal = (gx, gy);
            prev[start] = (start, "");
            q.Enqueue(start);

            while (q.Count > 0)
            {
                var cur = q.Dequeue();
                if (cur == goal) break;
                for (var i = 0; i < 4; i++)
                {
                    var dir = (Direction)i;
                    if (town.GetEdge(cur.X, cur.Y, dir).Kind == EdgeKind.Wall) continue;
                    Directions.Offset(dir, out var dx, out var dy);
                    var next = (cur.X + dx, cur.Y + dy);
                    if (!town.Walkable(next.Item1, next.Item2) || prev.ContainsKey(next)) continue;
                    prev[next] = (cur, Directions.ToGlyph(dir).ToLowerInvariant());
                    q.Enqueue(next);
                }
            }

            if (!prev.ContainsKey(goal)) return null;
            var rev = new List<string>();
            var node = goal;
            while (node != start)
            {
                var step = prev[node];
                rev.Add(step.Dir);
                node = step.From;
            }
            rev.Reverse();
            return rev;
        }

        /// <summary>Advances one auto-walk step; cancels on combat, blocked path, or arrival.</summary>
        private void StepAutoWalk(CommandResult result, PlayerState player)
        {
            if (player.AutoWalkSteps.Count == 0) return;
            if (player.BattleId != null || player.Character.Area != AreaKind.Town)
            {
                CancelAutoWalk(player);
                return;
            }

            var step = player.AutoWalkSteps[0];
            player.AutoWalkSteps.RemoveAt(0);

            var stepResult = new CommandResult();
            if (step == "leave")
            {
                TryHandleTownGridLeave(stepResult, player);
            }
            else if (Directions.TryParse(step, out var dir))
            {
                HandleMove(stepResult, player, dir, true);
            }
            else
            {
                CancelAutoWalk(player);
                return;
            }

            foreach (var msg in stepResult.Messages)
            {
                result.Messages.Add(msg);
            }

            if (!stepResult.Ok)
            {
                CancelAutoWalk(player);
                var zh = Loc.IsChinese(Lang(player));
                result.Add(player.Name, zh ? "路徑受阻，自動尋路已停止。" : "Path blocked; auto-walk stopped.");
                return;
            }

            if (player.AutoWalkSteps.Count == 0)
            {
                var arrived = player.AutoWalkTarget;
                player.AutoWalkTarget = null;
                if (!string.IsNullOrEmpty(arrived))
                {
                    var zh = Loc.IsChinese(Lang(player));
                    result.Add(player.Name, zh ? $"已抵達{arrived}。" : $"Arrived at {arrived}.");
                }
            }
        }
    }
}
