using System;
using System.Collections.Generic;

namespace Game.Core
{
    /// <summary>
    /// 第一層手工地城。之後可換成程序生成，但座標與佔格規則維持不變。
    /// 圖例：#牆 .地板 S入口 E出口 C寶箱 G哥布林 L史萊姆 M骷髏
    /// </summary>
    public sealed class DungeonMap
    {
        public const int MaxOccupantsPerTile = 4;

        public int Width { get; }
        public int Height { get; }
        public DungeonTile[,] Tiles { get; }
        public int StartX { get; }
        public int StartY { get; }

        public DungeonMap(int width, int height, DungeonTile[,] tiles, int startX, int startY)
        {
            Width = width;
            Height = height;
            Tiles = tiles;
            StartX = startX;
            StartY = startY;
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
            // 入口附近就有哥布林，方便第一輪試玩：從 S 向東走兩步即遭遇。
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

            return FromAscii(rows);
        }

        public static DungeonMap FromAscii(string[] rows)
        {
            if (rows == null || rows.Length == 0)
            {
                throw new ArgumentException("地圖不可為空。", nameof(rows));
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
                    throw new ArgumentException("地圖每一列寬度必須相同。");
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
                        Description = "厚實的石牆擋住去路。"
                    };

                    switch (ch)
                    {
                        case '#':
                            tile.Kind = TileKind.Wall;
                            break;
                        case 'S':
                            tile.Kind = TileKind.Start;
                            tile.Description = "地城入口。潮濕的階梯通往城鎮，火把在牆上噼啪作響。";
                            startX = x;
                            startY = y;
                            break;
                        case 'E':
                            tile.Kind = TileKind.Exit;
                            tile.Description = "深處的石門。推開後可以返回城鎮。";
                            break;
                        case 'C':
                            tile.Kind = TileKind.Chest;
                            tile.Description = "角落放著一只落滿灰塵的寶箱。";
                            break;
                        case 'G':
                        case 'L':
                        case 'M':
                            tile.Kind = TileKind.Floor;
                            tile.Monsters.Add(MonsterCatalog.FromGlyph(ch, depth));
                            tile.Description = DescribeFloor(x, y, depth) + "這裡有怪物徘徊。";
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

        private static string DescribeFloor(int x, int y, int depth)
        {
            if (depth <= 1)
            {
                return "石板地面微微潮濕，牆上長著青苔。座標 (" + x + "," + y + ")。";
            }

            if (depth == 2)
            {
                return "甬道轉暗，空氣帶著霉味。座標 (" + x + "," + y + ")。";
            }

            return "深處迴廊，腳步聲被黑暗吞沒。座標 (" + x + "," + y + ")。";
        }
    }
}
