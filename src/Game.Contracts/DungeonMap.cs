using System;
using System.Collections.Generic;

namespace Game.Core
{
    /// <summary>
    /// Hand-built first dungeon floor. Later floors can be procedural; coordinates and occupancy stay the same.
    /// Legend: # wall, . floor, S start, E exit, C chest, G goblin, L slime, M skeleton.
    /// </summary>
    public sealed class DungeonMap
    {
        public const int MaxOccupantsPerTile = 4;

        public int Width { get; }
        public int Height { get; }
        public DungeonTile[,] Tiles { get; }
        public int StartX { get; }
        public int StartY { get; }
        public EdgeStore Edges { get; } = new EdgeStore();
        public int LevelDepth { get; set; } = 1;
        public double DangerRating { get; set; } = 1.0;

        public DungeonMap(int width, int height, DungeonTile[,] tiles, int startX, int startY)
        {
            Width = width;
            Height = height;
            Tiles = tiles;
            StartX = startX;
            StartY = startY;
            BuildEdgesFromTiles();
        }

        public DungeonTile this[int x, int y]
        {
            get { return Tiles[x, y]; }
        }

        public bool InBounds(int x, int y)
        {
            return x >= 0 && y >= 0 && x < Width && y < Height;
        }

        public bool Walkable(int x, int y)
        {
            return InBounds(x, y) && Tiles[x, y].Walkable;
        }

        public static string Key(int x, int y)
        {
            return x + "," + y;
        }

        public static DungeonMap CreateDefault()
        {
            // A goblin sits two steps east of the start so a first session reaches combat quickly.
            var rows = new[]
            {
                "################",
                "#S.G...#....C..#",
                "#.###.##.#####.#",
                "#...#....#...#.#",
                "###.#.####.#.#.#",
                "#L..#......#.#.#",
                "#.###.######.#.#",
                "#...#........#.#",
                "###.#.######.#.#",
                "#C..#.#....#...#",
                "#.###.#.##.###.#",
                "#.....#..M....E#",
                "################"
            };

            var map = FromAscii(rows);
            // Sample thin-wall doors between walkable tiles (off the main (1,1)->(3,1) tutorial path)
            map.SetDoor(5, 3, Direction.East, DoorState.Closed, "",
                "A banded oak door with a brass ring handle.", "一扇鑲鐵的橡木門，門上掛著銅環把手。",
                "The oak door's inner face is reinforced with iron bolts.", "橡木門的內側以鐵栓加固。");
            map.SetDoor(10, 3, Direction.East, DoorState.Locked, "iron-key",
                "A heavy iron-bound door with a rusted keyhole.", "一扇沉重的包鐵木門，上面有生鏽的鑰匙孔。",
                "A sturdy iron latch secures this side of the door.", "這側門板上裝著堅固的鐵門閂。");
            return map;
        }

        public static DungeonMap FromAscii(string[] rows)
        {
            if (rows == null || rows.Length == 0)
            {
                throw new ArgumentException("Map cannot be empty.", nameof(rows));
            }

            var height = rows.Length;
            var width = rows[0].Length;
            var tiles = new DungeonTile[width, height];
            var startX = 1;
            var startY = 1;

            for (var y = 0; y < height; y++)
            {
                if (rows[y].Length != width)
                {
                    throw new ArgumentException("Every map row must have the same width.");
                }

                for (var x = 0; x < width; x++)
                {
                    var ch = rows[y][x];
                    var depth = 1 + (x + y) / 6;
                    var tile = new DungeonTile
                    {
                        X = x,
                        Y = y,
                        Depth = depth,
                        Kind = TileKind.Wall,
                        Description = Loc.T("en", "tile.wall")
                    };

                    switch (ch)
                    {
                        case '#':
                            tile.Kind = TileKind.Wall;
                            break;
                        case 'S':
                            tile.Kind = TileKind.Start;
                            tile.Description = Loc.T("en", "tile.start");
                            startX = x;
                            startY = y;
                            break;
                        case 'E':
                            tile.Kind = TileKind.Exit;
                            tile.Description = Loc.T("en", "tile.exit");
                            break;
                        case 'C':
                            tile.Kind = TileKind.Chest;
                            tile.Description = Loc.T("en", "tile.chest");
                            tile.Chests.Add(new Chest { Id = "chest" });
                            break;
                        case 'G':
                        case 'L':
                        case 'M':
                            tile.Kind = TileKind.Floor;
                            tile.Monsters.Add(MonsterCatalog.FromGlyph(ch, depth));
                            tile.Description = DescribeFloor(x, y, depth) + Loc.T("en", "tile.monsters");
                            break;
                        default:
                            tile.Kind = TileKind.Floor;
                            tile.Description = DescribeFloor(x, y, depth);
                            break;
                    }

                    tiles[x, y] = tile;
                }
            }

            return new DungeonMap(width, height, tiles, startX, startY);
        }

        public List<Direction> Exits(int x, int y)
        {
            var list = new List<Direction>();
            foreach (Direction d in Enum.GetValues(typeof(Direction)))
            {
                int dx, dy;
                Directions.Offset(d, out dx, out dy);
                if (Walkable(x + dx, y + dy))
                {
                    list.Add(d);
                }
            }

            return list;
        }

        public bool CanReach(int x0, int y0, int x1, int y1)
        {
            if (!Walkable(x0, y0) || !Walkable(x1, y1))
            {
                return false;
            }

            var seen = new bool[Width, Height];
            var qx = new Queue<int>();
            var qy = new Queue<int>();
            qx.Enqueue(x0);
            qy.Enqueue(y0);
            seen[x0, y0] = true;
            while (qx.Count > 0)
            {
                var x = qx.Dequeue();
                var y = qy.Dequeue();
                if (x == x1 && y == y1)
                {
                    return true;
                }

                for (var i = 0; i < 4; i++)
                {
                    int dx, dy;
                    Directions.Offset((Direction)i, out dx, out dy);
                    var nx = x + dx;
                    var ny = y + dy;
                    if (Walkable(nx, ny) && !seen[nx, ny])
                    {
                        seen[nx, ny] = true;
                        qx.Enqueue(nx);
                        qy.Enqueue(ny);
                    }
                }
            }

            return false;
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
                        Directions.Offset(dir, out var dx, out var dy);
                        var nx = x + dx;
                        var ny = y + dy;
                        var open = Walkable(nx, ny);
                        var edge = Edges.GetOrCreate(x, y, dir, open ? EdgeKind.Open : EdgeKind.Wall);
                        edge.Kind = open ? EdgeKind.Open : EdgeKind.Wall;
                    }
                }
            }
        }

        public TileEdge GetEdge(int x, int y, Direction dir)
        {
            var existing = Edges.TryGet(x, y, dir);
            if (existing != null) return existing;
            Directions.Offset(dir, out var dx, out var dy);
            var open = Walkable(x, y) && Walkable(x + dx, y + dy);
            return Edges.GetOrCreate(x, y, dir, open ? EdgeKind.Open : EdgeKind.Wall);
        }

        public void SetDoor(int x, int y, Direction dir, DoorState state = DoorState.Closed, string keyItemId = "",
            string frontEn = "", string frontZh = "", string backEn = "", string backZh = "")
        {
            var edge = GetEdge(x, y, dir);
            edge.Kind = EdgeKind.Door;
            edge.DoorState = state;
            edge.KeyItemId = keyItemId ?? "";
            edge.FrontDescEn = frontEn ?? "";
            edge.FrontDescZh = frontZh ?? "";
            edge.BackDescEn = backEn ?? "";
            edge.BackDescZh = backZh ?? "";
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
                    if (d < bestDist)
                    {
                        bestDist = d;
                        bestX = tx;
                        bestY = ty;
                    }
                }
            }
        }

        private static string DescribeFloor(int x, int y, int depth)
        {
            if (depth <= 1)
            {
                return Loc.F("en", "tile.floor1", x, y);
            }

            if (depth == 2)
            {
                return Loc.F("en", "tile.floor2", x, y);
            }

            return Loc.F("en", "tile.floor3", x, y);
        }
    }
}
