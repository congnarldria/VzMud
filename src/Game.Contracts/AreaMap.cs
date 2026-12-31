using System;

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
        Stage = 11
    }

    public sealed class AreaTile
    {
        public int X { get; set; }
        public int Y { get; set; }
        public AreaTileKind Kind { get; set; }

        public bool Walkable
        {
            get { return Kind != AreaTileKind.Wall; }
        }
    }

    /// <summary>
    /// Grid used to draw town, arena, and later areas. Town rooms sit on named tiles.
    /// </summary>
    public sealed class AreaMap
    {
        public string Id { get; }
        public int Width { get; }
        public int Height { get; }
        public AreaTile[,] Tiles { get; }
        public int StartX { get; }
        public int StartY { get; }

        public AreaMap(string id, int width, int height, AreaTile[,] tiles, int startX, int startY)
        {
            Id = id;
            Width = width;
            Height = height;
            Tiles = tiles;
            StartX = startX;
            StartY = startY;
        }

        public AreaTile this[int x, int y]
        {
            get { return Tiles[x, y]; }
        }

        public bool InBounds(int x, int y)
        {
            return x >= 0 && y >= 0 && x < Width && y < Height;
        }

        public static AreaMap CreateTown()
        {
            // North is Y-1. Tavern is north of the square, the gate is east, streets fill the rest.
            return FromAscii(MapIds.Town, new[]
            {
                "#########",
                "#T.P.B..#",
                "#.......#",
                "#S.W...G#",
                "#K.R.M..#",
                "#.......#",
                "#########"
            }, 1, 3);
        }

        public static AreaMap CreateArena()
        {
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
            switch (room)
            {
                case TownRoom.Tavern:
                    x = 1;
                    y = 1;
                    return;
                case TownRoom.DungeonGate:
                    x = 5;
                    y = 3;
                    return;
                case TownRoom.Arena:
                    x = 2;
                    y = 2;
                    return;
                case TownRoom.Hall:
                    x = 3;
                    y = 3;
                    return;
                case TownRoom.Tower:
                    x = 5;
                    y = 4;
                    return;
                case TownRoom.Alley:
                    x = 1;
                    y = 4;
                    return;
                case TownRoom.Temple:
                    x = 3;
                    y = 1;
                    return;
                case TownRoom.Lodge:
                    x = 3;
                    y = 4;
                    return;
                case TownRoom.Stage:
                    x = 5;
                    y = 1;
                    return;
                default:
                    x = 1;
                    y = 3;
                    return;
            }
        }

        public static string KindName(AreaTile tile)
        {
            switch (tile.Kind)
            {
                case AreaTileKind.Wall: return "wall";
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
                default: return "floor";
            }
        }

        public static char Glyph(AreaTile tile)
        {
            switch (tile.Kind)
            {
                case AreaTileKind.Wall: return '#';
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
