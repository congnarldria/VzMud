using System;
using System.Collections.Generic;

namespace Game.Core
{
    /// <summary>
    /// Stable map ids for explored-tile keys. Bare "x,y" keys from older saves belong to dungeon floor 1.
    /// </summary>
    public static class MapIds
    {
        public const string Town = "town";
        public const string Arena = "arena";
        public const string DefaultDungeon = "dungeon:1";

        public static string Dungeon(int floor)
        {
            if (floor < 1)
            {
                floor = 1;
            }

            return "dungeon:" + floor;
        }

        public static string TileKey(int x, int y)
        {
            return x + "," + y;
        }

        public static string ExploreKey(string mapId, int x, int y)
        {
            return mapId + "|" + TileKey(x, y);
        }

        public static bool IsBareTileKey(string? key)
        {
            if (string.IsNullOrWhiteSpace(key) || key.IndexOf('|') >= 0)
            {
                return false;
            }

            var comma = key.IndexOf(',');
            if (comma <= 0 || comma != key.LastIndexOf(',') || comma == key.Length - 1)
            {
                return false;
            }

            int x;
            int y;
            return int.TryParse(key.Substring(0, comma), out x) &&
                   int.TryParse(key.Substring(comma + 1), out y);
        }

        public static string MigrateKey(string key)
        {
            if (!IsBareTileKey(key))
            {
                return key;
            }

            return DefaultDungeon + "|" + key;
        }

        public static List<string> MigrateKeys(IEnumerable<string>? keys)
        {
            var migrated = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            if (keys == null)
            {
                return migrated;
            }

            foreach (var key in keys)
            {
                if (string.IsNullOrWhiteSpace(key))
                {
                    continue;
                }

                var next = MigrateKey(key.Trim());
                if (seen.Add(next))
                {
                    migrated.Add(next);
                }
            }

            return migrated;
        }
    }
}
