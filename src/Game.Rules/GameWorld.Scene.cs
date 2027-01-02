using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Core
{
    public sealed partial class GameWorld
    {
        /// <summary>Prop kinds the web client can draw. Anything else in content is ignored.</summary>
        public static readonly HashSet<string> KnownSceneProps = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "fountain", "spring", "pigeons", "stall", "crates", "fruit", "noticeboard", "adventurers", "archway", "forgeglow",
            "pillar", "stairwell", "brazier", "runes", "laundry", "barrel", "cellardoor", "chalkmarks", "rainpipe",
            "sand", "stands", "benches", "pennants", "spectators", "rail",
            "beams", "hearth", "fire", "table", "stool", "dice", "counter", "bar", "shelves", "mugs", "fruitbasket",
            "weaponrack", "shields", "banner", "banners", "dummy",
            "bookshelves", "bookshelf", "astrolabe", "candles", "alembic", "circle",
            "stainedglass", "pews", "bench", "altar", "statue", "censer", "basin", "offerings",
            "bowrack", "pelts", "lanterns", "stage",
            "tree", "trees", "grass", "well", "torch", "torches",
            "moss", "bones", "water", "rubble", "webs", "chains", "gargoyle", "grate", "pottery", "crystals"
        };

        private static readonly HashSet<string> KnownScenePositions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ahead", "center", "left", "right", "far", "near", "far-left", "far-right", "near-left", "near-right"
        };

        private static readonly HashSet<string> OutdoorTownRooms = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "square", "gate", "alley"
        };

        private static int StableSeed(string key)
        {
            unchecked
            {
                var h = 2166136261u;
                foreach (var ch in key ?? "")
                {
                    h ^= ch;
                    h *= 16777619u;
                }
                return (int)(h & 0x7fffffff);
            }
        }

        private static string CleanColor(string? color)
        {
            if (string.IsNullOrWhiteSpace(color)) return "";
            var c = color.Trim();
            if (c.Length != 7 && c.Length != 4) return "";
            if (c[0] != '#') return "";
            for (var i = 1; i < c.Length; i++)
            {
                if (!Uri.IsHexDigit(c[i])) return "";
            }
            return c;
        }

        /// <summary>Copies authored props, dropping unknown types and normalising positions.</summary>
        public static List<ScenePropView> NormalizeSceneProps(IEnumerable<SceneProp>? props)
        {
            var list = new List<ScenePropView>();
            if (props == null) return list;
            foreach (var p in props)
            {
                if (p == null || string.IsNullOrWhiteSpace(p.Type)) continue;
                var type = p.Type.Trim().ToLowerInvariant();
                if (!KnownSceneProps.Contains(type)) continue;
                var pos = (p.Pos ?? "").Trim().ToLowerInvariant();
                if (!KnownScenePositions.Contains(pos)) pos = "ahead";
                list.Add(new ScenePropView
                {
                    Type = type,
                    Pos = pos,
                    Color = CleanColor(p.Color),
                    Color2 = CleanColor(p.Color2),
                    Near = (p.Near ?? "").Trim().ToLowerInvariant()
                });
            }
            return list;
        }

        private RoomOverride? FindSceneRoom(string mapId, string? roomKey, int x, int y)
        {
            foreach (var room in Content.Rooms)
            {
                if (room == null || !string.Equals(room.MapId, mapId, StringComparison.OrdinalIgnoreCase)) continue;
                if (roomKey != null)
                {
                    if (string.Equals(room.Room, roomKey, StringComparison.OrdinalIgnoreCase)) return room;
                }
                else if (room.X == x && room.Y == y && string.IsNullOrEmpty(room.Room))
                {
                    return room;
                }
            }
            return null;
        }

        private void FillScene(PlayerState player, FirstPersonView view)
        {
            var c = player.Character;
            if (c.Area == AreaKind.Town)
            {
                var map = CurrentAreaMap(player);
                var mapId = CurrentMapId(player);
                var interior = TownGrid.FindInteriorByMapId(mapId);
                var tile = map.InBounds(c.X, c.Y) ? map[c.X, c.Y] : null;

                if (interior != null)
                {
                    var key = interior.Id;
                    var room = FindSceneRoom("town", key, c.X, c.Y) ??
                               (string.Equals(mapId, MapIds.Arena, StringComparison.OrdinalIgnoreCase)
                                   ? FindSceneRoom("arena", null, 2, 2)
                                   : null);
                    view.SceneKey = "town:" + key;
                    view.SceneSeed = StableSeed(view.SceneKey);
                    view.SceneStyle = string.IsNullOrWhiteSpace(interior.SceneStyle) ? "interior" : interior.SceneStyle.Trim().ToLowerInvariant();
                    var props = NormalizeSceneProps(room?.Scene);
                    OrientInteriorSceneProps(player, props);
                    AddFacingRelativeInteriorProps(player, map, props);
                    if (tile != null && !string.IsNullOrWhiteSpace(tile.ObjectPropType) &&
                        KnownSceneProps.Contains(tile.ObjectPropType) &&
                        !props.Any(p => string.Equals(p.Type, tile.ObjectPropType, StringComparison.OrdinalIgnoreCase)))
                    {
                        props.Insert(0, new ScenePropView { Type = tile.ObjectPropType.ToLowerInvariant(), Pos = "ahead" });
                    }
                    view.Scene = props;
                    FillRelativeExits(player, view);
                    return;
                }

                if (tile != null && !string.IsNullOrWhiteSpace(tile.LandmarkId))
                {
                    var key = tile.LandmarkId;
                    var room = FindSceneRoom("town", key, c.X, c.Y);
                    view.SceneKey = "town:" + key;
                    view.SceneSeed = StableSeed(view.SceneKey);
                    view.SceneStyle = "city";
                    view.Scene = NormalizeSceneProps(room?.Scene);
                    FillRelativeExits(player, view);
                    return;
                }

                view.SceneKey = $"town:{c.X},{c.Y}";
                view.SceneSeed = StableSeed(view.SceneKey);
                view.SceneStyle = "city";
                var streetProps = new List<ScenePropView>();
                // Show lanterns next to building doorways on the street
                for (var i = 0; i < 4; i++)
                {
                    if (map.TryGetPortal(c.X, c.Y, (Direction)i, out _))
                    {
                        streetProps.Add(new ScenePropView { Type = "lanterns", Pos = "near-right" });
                        break;
                    }
                }
                view.Scene = streetProps;
                FillRelativeExits(player, view);
                return;
            }

            var dMapId = CurrentMapId(player);
            view.SceneKey = dMapId + ":" + c.X + "," + c.Y;
            view.SceneSeed = StableSeed(view.SceneKey);
            var over = FindSceneRoom(dMapId, null, c.X, c.Y);
            if (over != null && string.Equals(over.SceneStyle, "arena", StringComparison.OrdinalIgnoreCase))
            {
                view.SceneStyle = "arena";
                view.Scene = NormalizeSceneProps(over.Scene);
                return;
            }

            view.SceneStyle = "dungeon";
            if (over?.Scene != null && over.Scene.Count > 0)
            {
                view.Scene = NormalizeSceneProps(over.Scene);
                return;
            }

            view.Scene = DungeonSceneFromDescription(player, c.X, c.Y);
        }

        private void FillRelativeExits(PlayerState player, FirstPersonView view)
        {
            var c = player.Character;
            var exits = new HashSet<string>(TownExitsAt(player).Select(e => e.Dir), StringComparer.OrdinalIgnoreCase);
            var facing = c.Facing;
            var relative = new Dictionary<string, Direction>
            {
                ["ahead"] = facing,
                ["left"] = Directions.TurnLeft(facing),
                ["right"] = Directions.TurnRight(facing),
                ["behind"] = Directions.Opposite(facing)
            };
            foreach (var pair in relative)
            {
                var token = Directions.ToGlyph(pair.Value).ToLowerInvariant();
                if (exits.Contains(token)) view.RelativeExits[pair.Key] = token;
            }
            if (exits.Contains("u")) view.RelativeExits["up"] = "u";
            if (exits.Contains("d")) view.RelativeExits["down"] = "d";
        }

        /// <summary>
        /// Authored interior props assume the visitor faces north. Rotate those positions
        /// so the hearth, counter, and door stay on the correct wall after turning.
        /// </summary>
        private static void OrientInteriorSceneProps(PlayerState player, List<ScenePropView> props)
        {
            var facing = player.Character.Facing;
            if (facing == Direction.North) return;

            foreach (var prop in props)
            {
                var pos = (prop.Pos ?? "ahead").ToLowerInvariant();
                var (lateral, depth) = pos switch
                {
                    "left" or "near-left" or "far-left" => (-1, pos.StartsWith("far", StringComparison.Ordinal) ? 2 : pos.StartsWith("near", StringComparison.Ordinal) ? 0 : 1),
                    "right" or "near-right" or "far-right" => (1, pos.StartsWith("far", StringComparison.Ordinal) ? 2 : pos.StartsWith("near", StringComparison.Ordinal) ? 0 : 1),
                    "near" => (0, 0),
                    "far" => (0, 2),
                    "center" => (0, 1),
                    _ => (0, 1)
                };

                // Canonical view faces north: ahead is -Y, right is +X.
                var dx = lateral;
                var dy = -depth;
                int rdx, rdy;
                switch (facing)
                {
                    case Direction.East:
                        rdx = -dy; rdy = dx; break;
                    case Direction.South:
                        rdx = -dx; rdy = -dy; break;
                    case Direction.West:
                        rdx = dy; rdy = -dx; break;
                    default:
                        rdx = dx; rdy = dy; break;
                }

                if (rdy > 0 && Math.Abs(rdy) >= Math.Abs(rdx))
                    prop.Pos = "behind";
                else if (rdy < 0 && Math.Abs(rdy) >= Math.Abs(rdx))
                    prop.Pos = rdx < 0 ? "far-left" : rdx > 0 ? "far-right" : "far";
                else if (rdx < 0)
                    prop.Pos = "left";
                else if (rdx > 0)
                    prop.Pos = "right";
                else
                    prop.Pos = "ahead";
            }

            props.RemoveAll(p => string.Equals(p.Pos, "behind", StringComparison.OrdinalIgnoreCase));
        }

        private void AddFacingRelativeInteriorProps(PlayerState player, AreaMap map, List<ScenePropView> props)
        {
            var c = player.Character;
            var facing = c.Facing;
            var left = Directions.TurnLeft(facing);
            var right = Directions.TurnRight(facing);
            Directions.Offset(facing, out var fx, out var fy);
            Directions.Offset(left, out var lx, out var ly);
            Directions.Offset(right, out var rx, out var ry);

            void Consider(int x, int y, string pos)
            {
                if (!map.InBounds(x, y)) return;
                var tile = map[x, y];
                if (string.IsNullOrWhiteSpace(tile.ObjectPropType) || !KnownSceneProps.Contains(tile.ObjectPropType)) return;
                var type = tile.ObjectPropType.ToLowerInvariant();
                if (props.Any(p => string.Equals(p.Type, type, StringComparison.OrdinalIgnoreCase) &&
                                   string.Equals(p.Pos, pos, StringComparison.OrdinalIgnoreCase))) return;
                props.Add(new ScenePropView { Type = type, Pos = pos });
            }

            Consider(c.X, c.Y, "near");
            Consider(c.X + fx, c.Y + fy, "ahead");
            Consider(c.X + lx, c.Y + ly, "left");
            Consider(c.X + rx, c.Y + ry, "right");
            Consider(c.X - fx, c.Y - fy, "near");
        }

        /// <summary>Keyword fallback: scenery inferred from the tile description in both languages.</summary>
        private List<ScenePropView> DungeonSceneFromDescription(PlayerState player, int x, int y)
        {
            var tile = Map[x, y];
            var text = (DungeonSceneText(tile) ?? "").ToLowerInvariant();
            var props = new List<ScenePropView>();
            void Add(string type, string pos)
            {
                if (props.Any(p => p.Type == type)) return;
                props.Add(new ScenePropView { Type = type, Pos = pos });
            }

            bool Has(params string[] words) => words.Any(w => text.Contains(w, StringComparison.Ordinal));

            if (Has("moss", "lichen", "青苔", "苔蘚", "地衣")) Add("moss", "left");
            if (Has("bone", "skull", "骨")) Add("bones", "near-right");
            if (Has("puddle", "water", "drip", "rivulet", "水", "積水")) Add("water", "near");
            if (Has("torch", "brazier", "sconce", "火炬", "燭")) Add("torch", "right");
            if (Has("rubble", "collapsed", "shard", "broken pottery", "碎", "瓦礫", "倒塌")) Add("rubble", "near-left");
            if (Has("cobweb", "web", "蛛網", "蜘蛛")) Add("webs", "far");
            if (Has("chain", "鎖鏈", "鐵鍊")) Add("chains", "far");
            if (Has("gargoyle", "石像鬼")) Add("gargoyle", "far-right");
            if (Has("grate", "鐵柵", "格柵")) Add("grate", "ahead");
            if (Has("crate", "木箱")) Add("crates", "right");
            if (Has("pillar", "column", "柱")) Add("pillar", "left");
            if (Has("crystal", "mineral salt", "結晶")) Add("crystals", "right");
            if (tile.Kind == TileKind.Start || tile.Kind == TileKind.Exit) Add("stairwell", "ahead");
            if (props.Count == 0) Add("rubble", "near-left");
            return props.Take(5).ToList();
        }

        private string DungeonSceneText(DungeonTile tile)
        {
            var variantKey = tile.Kind == TileKind.Start ? "start"
                : tile.Kind == TileKind.Exit ? "exit"
                : tile.Kind == TileKind.Chest ? "chest"
                : (tile.Depth <= 1 ? "floor1" : tile.Depth == 2 ? "floor2" : "floor3");
            var sb = new System.Text.StringBuilder();
            if (Content.World?.DungeonTileDescriptions != null &&
                Content.World.DungeonTileDescriptions.TryGetValue(variantKey, out var variants) &&
                variants != null && variants.Count > 0)
            {
                var hash = unchecked((tile.X * 73856093) ^ (tile.Y * 19349663) ^ (tile.Depth * 83492791));
                var picked = variants[(int)((uint)hash % (uint)variants.Count)];
                sb.Append(picked.En).Append(' ').Append(picked.Zh);
            }
            foreach (var room in Content.Rooms)
            {
                if (room?.X == tile.X && room.Y == tile.Y && !string.IsNullOrWhiteSpace(room.Description))
                {
                    sb.Append(' ').Append(room.Description).Append(' ').Append(room.ZhDescription);
                }
            }
            return sb.ToString();
        }
    }
}
