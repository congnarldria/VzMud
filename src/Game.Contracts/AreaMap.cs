using System;
using System.Collections.Generic;

namespace Game.Core
{
    public enum AreaTileKind
    {
        Wall = 0,
        Floor = 1,
        Square = 2,
        Tavern = 3,
        Gate = 4,
        Arena = 5,
        Hall = 6,
        Tower = 7,
        Alley = 8,
        Temple = 9,
        Lodge = 10,
        Stage = 11,
        Building = 12,
        Plaza = 13,
        Street = 14,
        Stairs = 15,
        Counter = 16,
        Hearth = 17,
        Altar = 18
    }

    public sealed class AreaTile
    {
        public int X { get; set; }
        public int Y { get; set; }
        public AreaTileKind Kind { get; set; }
        public string District { get; set; } = "";
        public string LandmarkId { get; set; } = "";
        public string BuildingId { get; set; } = "";
        public string TileType { get; set; } = "";
        public string ObjectPropType { get; set; } = "";
        public string ObjectName { get; set; } = "";
        public string ObjectZhName { get; set; } = "";
        public string Label { get; set; } = "";
        public string ZhLabel { get; set; } = "";
        public bool Blocked { get; set; }

        public List<TileStateInstance> States { get; set; } = new List<TileStateInstance>();

        public bool Walkable
        {
            get { return Kind != AreaTileKind.Wall && Kind != AreaTileKind.Building && !Blocked; }
        }
    }

    /// <summary>
    /// Grid used to draw town, interiors, arena, and later areas.
    /// Single source of truth for exits, walls, doors, maps, and 3D view.
    /// </summary>
    public sealed class AreaMap
    {
        public string Id { get; }
        public int Width { get; }
        public int Height { get; }
        public AreaTile[,] Tiles { get; }
        public int StartX { get; }
        public int StartY { get; }
        public EdgeStore Edges { get; } = new EdgeStore();
        public Dictionary<(int X, int Y, Direction Dir), DoorPortal> Portals { get; } =
            new Dictionary<(int X, int Y, Direction Dir), DoorPortal>();
        public string BuildingId { get; set; } = "";
        public string SceneStyle { get; set; } = "city";
        public string Name { get; set; } = "";
        public string ZhName { get; set; } = "";
        public string Description { get; set; } = "";
        public string ZhDescription { get; set; } = "";

        public AreaMap(string id, int width, int height, AreaTile[,] tiles, int startX, int startY)
        {
            Id = id;
            Width = width;
            Height = height;
            Tiles = tiles;
            StartX = startX;
            StartY = startY;
            BuildEdgesFromTiles();
        }

        public AreaTile this[int x, int y]
        {
            get { return Tiles[x, y]; }
        }

        public bool Walkable(int x, int y) => InBounds(x, y) && Tiles[x, y].Walkable;

        public bool TryGetPortal(int x, int y, Direction dir, out DoorPortal? portal)
        {
            return Portals.TryGetValue((x, y, dir), out portal);
        }

        public void AddPortal(int x, int y, Direction dir, DoorPortal portal)
        {
            Portals[(x, y, dir)] = portal;
            var edge = Edges.GetOrCreate(x, y, dir, EdgeKind.Door);
            edge.Kind = EdgeKind.Door;
            edge.DoorState = DoorState.Open;
        }

        public IEnumerable<Direction> Exits(int x, int y)
        {
            for (var i = 0; i < 4; i++)
            {
                var dir = (Direction)i;
                if (Portals.ContainsKey((x, y, dir)))
                {
                    yield return dir;
                    continue;
                }

                var edge = GetEdge(x, y, dir);
                if (edge.Kind == EdgeKind.Wall) continue;
                Directions.Offset(dir, out var dx, out var dy);
                if (Walkable(x + dx, y + dy))
                {
                    yield return dir;
                }
            }
        }

        public void BuildEdgesFromTiles()
        {
            for (var y = 0; y < Height; y++)
            {
                for (var x = 0; x < Width; x++)
                {
                    if (!Tiles[x, y].Walkable) continue;
                    for (var i = 0; i < 4; i++)
                    {
                        var dir = (Direction)i;
                        if (Portals.ContainsKey((x, y, dir)))
                        {
                            var pe = Edges.GetOrCreate(x, y, dir, EdgeKind.Door);
                            pe.Kind = EdgeKind.Door;
                            pe.DoorState = DoorState.Open;
                            continue;
                        }
                        Directions.Offset(dir, out var dx, out var dy);
                        var open = Walkable(x + dx, y + dy);
                        var edge = Edges.GetOrCreate(x, y, dir, open ? EdgeKind.Open : EdgeKind.Wall);
                        edge.Kind = open ? EdgeKind.Open : EdgeKind.Wall;
                    }
                }
            }
        }

        public TileEdge GetEdge(int x, int y, Direction dir)
        {
            if (Portals.ContainsKey((x, y, dir)))
            {
                var pe = Edges.GetOrCreate(x, y, dir, EdgeKind.Door);
                pe.Kind = EdgeKind.Door;
                pe.DoorState = DoorState.Open;
                return pe;
            }
            var existing = Edges.TryGet(x, y, dir);
            if (existing != null) return existing;
            Directions.Offset(dir, out var dx, out var dy);
            var open = Walkable(x, y) && Walkable(x + dx, y + dy);
            return Edges.GetOrCreate(x, y, dir, open ? EdgeKind.Open : EdgeKind.Wall);
        }

        public void NearestWalkable(int x, int y, out int bestX, out int bestY)
        {
            if (Walkable(x, y)) { bestX = x; bestY = y; return; }
            bestX = StartX;
            bestY = StartY;
            var bestDist = int.MaxValue;
            for (var ty = 0; ty < Height; ty++)
            {
                for (var tx = 0; tx < Width; tx++)
                {
                    if (!Tiles[tx, ty].Walkable) continue;
                    var d = Math.Abs(tx - x) + Math.Abs(ty - y);
                    if (d < bestDist) { bestDist = d; bestX = tx; bestY = ty; }
                }
            }
        }

        public bool InBounds(int x, int y)
        {
            return x >= 0 && y >= 0 && x < Width && y < Height;
        }

        public static AreaMap CreateTown()
        {
            return BuildTownAndInteriors(TownGridData.CreateDefault(), out _);
        }

        public static AreaMap BuildTownAndInteriors(TownGridData data, out Dictionary<string, AreaMap> interiors)
        {
            interiors = new Dictionary<string, AreaMap>(StringComparer.OrdinalIgnoreCase);
            if (data == null || data.Rows == null || data.Rows.Count == 0)
            {
                data = TownGridData.CreateDefault();
            }

            var height = data.Rows.Count;
            var width = data.Rows[0].Length;
            var tiles = new AreaTile[width, height];
            for (var y = 0; y < height; y++)
            {
                var row = data.Rows[y];
                for (var x = 0; x < width; x++)
                {
                    var ch = x < row.Length ? row[x] : '#';
                    var key = ch.ToString();
                    data.Legend.TryGetValue(key, out var leg);
                    var tileType = leg?.TileType ?? (ch == '#' ? "wall" : "street");
                    var walkable = leg != null ? leg.Walkable : ch != '#';
                    var kind = KindFromTileType(tileType, leg?.LandmarkId, leg?.BuildingId, walkable);
                    tiles[x, y] = new AreaTile
                    {
                        X = x,
                        Y = y,
                        Kind = kind,
                        District = leg?.District ?? "",
                        LandmarkId = leg?.LandmarkId ?? "",
                        BuildingId = leg?.BuildingId ?? "",
                        TileType = tileType,
                        Label = leg?.Name ?? "",
                        ZhLabel = leg?.ZhName ?? "",
                        Blocked = !walkable
                    };
                }
            }

            var town = new AreaMap(MapIds.Town, width, height, tiles, data.StartX, data.StartY)
            {
                SceneStyle = "city",
                Name = "Town",
                ZhName = "城鎮"
            };

            foreach (var it in data.Interiors.Values)
            {
                var imap = BuildInterior(it);
                interiors[imap.Id] = imap;
                if (town.InBounds(it.OutsideX, it.OutsideY) && town.Walkable(it.OutsideX, it.OutsideY))
                {
                    var enterDir = TownGridData.ParseDirection(it.EnterFacing, Direction.North);
                    // Outside door faces the opposite of outsideFacing (or uses landmark doorDir)
                    var doorDir = Directions.Opposite(TownGridData.ParseDirection(it.OutsideFacing, Direction.South));
                    if (data.Landmarks.TryGetValue(it.Id, out var lm) && !string.IsNullOrWhiteSpace(lm.DoorDir))
                    {
                        doorDir = TownGridData.ParseDirection(lm.DoorDir, doorDir);
                    }
                    town.AddPortal(it.OutsideX, it.OutsideY, doorDir, new DoorPortal
                    {
                        TargetMapId = imap.Id,
                        TargetX = it.ExitX,
                        TargetY = it.ExitY,
                        TargetFacing = enterDir,
                        BuildingId = it.BuildingId,
                        Name = it.Name,
                        ZhName = it.ZhName,
                        IsExit = false
                    });
                }
            }

            return town;
        }

        public static AreaMap BuildInterior(TownInteriorDef def)
        {
            var height = def.Rows.Count;
            var width = def.Rows[0].Length;
            var tiles = new AreaTile[width, height];
            for (var y = 0; y < height; y++)
            {
                var row = def.Rows[y];
                for (var x = 0; x < width; x++)
                {
                    var ch = x < row.Length ? row[x] : '#';
                    var wall = ch == '#';
                    tiles[x, y] = new AreaTile
                    {
                        X = x,
                        Y = y,
                        Kind = wall ? AreaTileKind.Wall : AreaTileKind.Floor,
                        BuildingId = def.BuildingId,
                        TileType = wall ? "wall" : "floor",
                        Blocked = wall
                    };
                }
            }

            if (def.Objects != null)
            {
                foreach (var obj in def.Objects)
                {
                    if (obj.X < 0 || obj.Y < 0 || obj.X >= width || obj.Y >= height) continue;
                    var t = tiles[obj.X, obj.Y];
                    t.TileType = obj.TileType;
                    t.ObjectPropType = obj.PropType;
                    t.ObjectName = obj.Name;
                    t.ObjectZhName = obj.ZhName;
                    t.Blocked = !obj.Passable;
                    t.Kind = KindFromTileType(obj.TileType, null, def.BuildingId, obj.Passable);
                }
            }

            if (def.ExitX >= 0 && def.ExitY >= 0 && def.ExitX < width && def.ExitY < height)
            {
                tiles[def.ExitX, def.ExitY].LandmarkId = def.Id;
                tiles[def.ExitX, def.ExitY].Label = def.Name;
                tiles[def.ExitX, def.ExitY].ZhLabel = def.ZhName;
            }

            var mapId = string.IsNullOrWhiteSpace(def.MapId) ? "town:" + def.Id : def.MapId;
            var map = new AreaMap(mapId, width, height, tiles, def.ExitX, def.ExitY)
            {
                BuildingId = def.BuildingId,
                SceneStyle = string.IsNullOrWhiteSpace(def.SceneStyle) ? "interior" : def.SceneStyle,
                Name = def.Name,
                ZhName = def.ZhName,
                Description = def.Description,
                ZhDescription = def.ZhDescription
            };

            var exitDir = TownGridData.ParseDirection(def.ExitDir, Direction.South);
            var outsideFacing = TownGridData.ParseDirection(def.OutsideFacing, exitDir);
            map.AddPortal(def.ExitX, def.ExitY, exitDir, new DoorPortal
            {
                TargetMapId = MapIds.Town,
                TargetX = def.OutsideX,
                TargetY = def.OutsideY,
                TargetFacing = outsideFacing,
                BuildingId = "",
                Name = "Town Street",
                ZhName = "城鎮街道",
                IsExit = true
            });

            return map;
        }

        private static AreaTileKind KindFromTileType(string tileType, string? landmarkId, string? buildingId, bool walkable)
        {
            if (!walkable)
            {
                return string.Equals(tileType, "building", StringComparison.OrdinalIgnoreCase)
                    ? AreaTileKind.Building
                    : AreaTileKind.Wall;
            }
            switch ((landmarkId ?? "").ToLowerInvariant())
            {
                case "square": return AreaTileKind.Square;
                case "gate": return AreaTileKind.Gate;
                case "alley": return AreaTileKind.Alley;
                case "tavern": return AreaTileKind.Tavern;
                case "arena": return AreaTileKind.Arena;
                case "hall": return AreaTileKind.Hall;
                case "tower": return AreaTileKind.Tower;
                case "temple": return AreaTileKind.Temple;
                case "lodge": return AreaTileKind.Lodge;
                case "stage": return AreaTileKind.Stage;
            }
            switch ((tileType ?? "").ToLowerInvariant())
            {
                case "plaza": return AreaTileKind.Plaza;
                case "street": return AreaTileKind.Street;
                case "alley": return AreaTileKind.Alley;
                case "stairs": return AreaTileKind.Stairs;
                case "counter": return AreaTileKind.Counter;
                case "hearth": return AreaTileKind.Hearth;
                case "altar": return AreaTileKind.Altar;
                default: return AreaTileKind.Floor;
            }
        }

        public static AreaMap CreateArena()
        {
            var data = TownGridData.CreateDefault();
            BuildTownAndInteriors(data, out var interiors);
            if (interiors.TryGetValue(MapIds.Arena, out var arena)) return arena;
            return FromAscii(MapIds.Arena, new[]
            {
                "#####",
                "#...#",
                "#...#",
                "#...#",
                "#####"
            }, 2, 2);
        }

        public static AreaMap FromAscii(string id, string[] rows, int startX, int startY)
        {
            if (rows == null || rows.Length == 0)
            {
                throw new ArgumentException("Map cannot be empty.", nameof(rows));
            }

            var height = rows.Length;
            var width = rows[0].Length;
            var tiles = new AreaTile[width, height];
            for (var y = 0; y < height; y++)
            {
                if (rows[y].Length != width)
                {
                    throw new ArgumentException("Every map row must have the same width.");
                }

                for (var x = 0; x < width; x++)
                {
                    tiles[x, y] = new AreaTile
                    {
                        X = x,
                        Y = y,
                        Kind = KindFromGlyph(rows[y][x])
                    };
                }
            }

            return new AreaMap(id, width, height, tiles, startX, startY);
        }

        public void PositionOf(TownRoom room, out int x, out int y)
        {
            var data = TownGridData.CreateDefault();
            var lm = data.FindLandmarkByTownRoom(room);
            if (lm != null && string.Equals(lm.MapId, Id, StringComparison.OrdinalIgnoreCase))
            {
                x = lm.X;
                y = lm.Y;
                return;
            }
            if (lm != null && lm.OutsideX.HasValue && lm.OutsideY.HasValue && string.Equals(Id, MapIds.Town, StringComparison.OrdinalIgnoreCase))
            {
                x = lm.OutsideX.Value;
                y = lm.OutsideY.Value;
                return;
            }
            x = StartX;
            y = StartY;
        }

        public static string KindName(AreaTile tile)
        {
            switch (tile.Kind)
            {
                case AreaTileKind.Wall: return "wall";
                case AreaTileKind.Building: return "building";
                case AreaTileKind.Square: return "square";
                case AreaTileKind.Tavern: return "tavern";
                case AreaTileKind.Gate: return "gate";
                case AreaTileKind.Arena: return "arena";
                case AreaTileKind.Hall: return "hall";
                case AreaTileKind.Tower: return "tower";
                case AreaTileKind.Alley: return "alley";
                case AreaTileKind.Temple: return "temple";
                case AreaTileKind.Lodge: return "lodge";
                case AreaTileKind.Stage: return "stage";
                case AreaTileKind.Plaza: return "plaza";
                case AreaTileKind.Street: return "street";
                case AreaTileKind.Stairs: return "stairs";
                case AreaTileKind.Counter: return "counter";
                case AreaTileKind.Hearth: return "hearth";
                case AreaTileKind.Altar: return "altar";
                default: return "floor";
            }
        }

        public static char Glyph(AreaTile tile)
        {
            switch (tile.Kind)
            {
                case AreaTileKind.Wall: return '#';
                case AreaTileKind.Building: return '+';
                case AreaTileKind.Square: return 'S';
                case AreaTileKind.Tavern: return 'T';
                case AreaTileKind.Gate: return 'G';
                case AreaTileKind.Arena: return 'A';
                case AreaTileKind.Hall: return 'W';
                case AreaTileKind.Tower: return 'M';
                case AreaTileKind.Alley: return 'K';
                case AreaTileKind.Temple: return 'P';
                case AreaTileKind.Lodge: return 'R';
                case AreaTileKind.Stage: return 'B';
                case AreaTileKind.Stairs: return '>';
                case AreaTileKind.Counter: return '=';
                case AreaTileKind.Hearth: return '*';
                case AreaTileKind.Altar: return '^';
                default: return '.';
            }
        }

        private static AreaTileKind KindFromGlyph(char ch)
        {
            switch (ch)
            {
                case '#': return AreaTileKind.Wall;
                case 'S': return AreaTileKind.Square;
                case 'T': return AreaTileKind.Tavern;
                case 'G': return AreaTileKind.Gate;
                case 'A': return AreaTileKind.Arena;
                case 'W': return AreaTileKind.Hall;
                case 'M': return AreaTileKind.Tower;
                case 'K': return AreaTileKind.Alley;
                case 'P': return AreaTileKind.Temple;
                case 'R': return AreaTileKind.Lodge;
                case 'B': return AreaTileKind.Stage;
                default: return AreaTileKind.Floor;
            }
        }
    }
}
