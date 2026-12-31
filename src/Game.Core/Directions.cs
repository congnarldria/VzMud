using System;

namespace Game.Core
{
    /// <summary>方向與座標換算。</summary>
    public static class Directions
    {
        public static Direction TurnLeft(Direction facing)
        {
            return (Direction)(((int)facing + 3) % 4);
        }

        public static Direction TurnRight(Direction facing)
        {
            return (Direction)(((int)facing + 1) % 4);
        }

        public static Direction Opposite(Direction facing)
        {
            return (Direction)(((int)facing + 2) % 4);
        }

        public static void Offset(Direction direction, out int dx, out int dy)
        {
            switch (direction)
            {
                case Direction.North:
                    dx = 0;
                    dy = -1;
                    break;
                case Direction.East:
                    dx = 1;
                    dy = 0;
                    break;
                case Direction.South:
                    dx = 0;
                    dy = 1;
                    break;
                default:
                    dx = -1;
                    dy = 0;
                    break;
            }
        }

        public static string ToChinese(Direction direction)
        {
            switch (direction)
            {
                case Direction.North: return "北";
                case Direction.East: return "東";
                case Direction.South: return "南";
                default: return "西";
            }
        }

        public static string ToGlyph(Direction direction)
        {
            switch (direction)
            {
                case Direction.North: return "N";
                case Direction.East: return "E";
                case Direction.South: return "S";
                default: return "W";
            }
        }

        public static bool TryParse(string text, out Direction direction)
        {
            direction = Direction.North;
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }

            switch (text.Trim().ToLowerInvariant())
            {
                case "n":
                case "north":
                case "北":
                    direction = Direction.North;
                    return true;
                case "e":
                case "east":
                case "東":
                case "东":
                    direction = Direction.East;
                    return true;
                case "s":
                case "south":
                case "南":
                    direction = Direction.South;
                    return true;
                case "w":
                case "west":
                case "西":
                    direction = Direction.West;
                    return true;
                default:
                    return false;
            }
        }

        public static int Manhattan(int x1, int y1, int x2, int y2)
        {
            return Math.Abs(x1 - x2) + Math.Abs(y1 - y2);
        }
    }
}
