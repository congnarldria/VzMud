using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Core
{
    public sealed partial class GameWorld
    {
        private static List<string> TownVerticalExits(TownRoom room)
        {
            var exits = new List<string>();
            if (room == TownRoom.Square || room == TownRoom.DungeonGate) exits.Add("d");
            return exits;
        }

        private sealed class TownDisplayLayout
        {
            public Dictionary<TownRoom, (int X, int Y)> Rooms = new Dictionary<TownRoom, (int X, int Y)>();
            public List<TownDisplayRoute> Routes = new List<TownDisplayRoute>();
            public int Width;
            public int Height;
        }

        private sealed class TownDisplayRoute
        {
            public TownRoom From;
            public TownRoom To;
            public string Dir = "";
            public List<(int X, int Y)> Cells = new List<(int X, int Y)>();
        }

        private static (int X, int Y) TownDisplayOffset(string dir)
        {
            switch (dir)
            {
                case "n": return (0, -1);
                case "e": return (1, 0);
                case "s": return (0, 1);
                case "w": return (-1, 0);
                default: return (0, 0);
            }
        }

        private static string TownDisplayOpposite(string dir)
        {
            switch (dir)
            {
                case "n": return "s";
                case "e": return "w";
                case "s": return "n";
                case "w": return "e";
                default: return "";
            }
        }

        private static readonly Lazy<TownDisplayLayout> TownDisplay = new Lazy<TownDisplayLayout>(CreateTownDisplayLayout);

        // Lay out only the web map in the directions used by movement.
        // World coordinates and exploration records remain unchanged.
        private static TownDisplayLayout CreateTownDisplayLayout()
        {
            var rooms = new Dictionary<TownRoom, (int X, int Y)> { [TownRoom.Square] = (0, 0) };
            var order = new List<TownRoom> { TownRoom.Square };
            var routes = new List<TownDisplayRoute>();
            var occupied = new HashSet<(int X, int Y)> { (0, 0) };

            bool Arrange()
            {
                bool found = false;
                TownRoom from = TownRoom.Square, to = TownRoom.Square;
                string dir = "";
                foreach (var room in order)
                {
                    foreach (var exit in TownMoves(room))
                    {
                        if (!rooms.ContainsKey(exit.Value))
                        {
                            found = true;
                            from = room; to = exit.Value; dir = exit.Key;
                            break;
                        }
                    }
                    if (found) break;
                }

                if (!found)
                {
                    foreach (var start in (TownRoom[])Enum.GetValues(typeof(TownRoom)))
                    {
                        if (rooms.ContainsKey(start)) continue;
                        var p = (X: rooms.Values.Max(v => v.X) + 2, Y: 0);
                        rooms[start] = p; order.Add(start); occupied.Add(p);
                        if (Arrange()) return true;
                        rooms.Remove(start); order.RemoveAt(order.Count - 1); occupied.Remove(p);
                        return false;
                    }

                    // Any additional connections must also line up with their exits.
                    foreach (var room in order)
                    foreach (var exit in TownMoves(room))
                    {
                        if (routes.Any(r => (r.From == room && r.To == exit.Value) ||
                                            (r.From == exit.Value && r.To == room))) continue;
                        var a = rooms[room]; var b = rooms[exit.Value];
                        var d = TownDisplayOffset(exit.Key);
                        var distance = Math.Abs(b.X - a.X) + Math.Abs(b.Y - a.Y);
                        if (distance == 0 || a.X + d.X * distance != b.X || a.Y + d.Y * distance != b.Y)
                            return false;
                        var extra = new TownDisplayRoute { From = room, To = exit.Value, Dir = exit.Key };
                        for (var i = 1; i < distance; i++)
                        {
                            var p = (a.X + d.X * i, a.Y + d.Y * i);
                            if (occupied.Contains(p)) return false;
                            extra.Cells.Add(p);
                        }
                        foreach (var p in extra.Cells) occupied.Add(p);
                        routes.Add(extra);
                    }
                    return true;
                }

                var delta = TownDisplayOffset(dir);
                var origin = rooms[from];
                foreach (var distance in new[] { 2, 4 })
                {
                    var cells = new List<(int X, int Y)>();
                    var blocked = false;
                    for (var i = 1; i <= distance; i++)
                    {
                        var p = (origin.X + delta.X * i, origin.Y + delta.Y * i);
                        if (occupied.Contains(p)) { blocked = true; break; }
                        cells.Add(p);
                    }
                    if (blocked) continue;

                    var target = cells[cells.Count - 1];
                    var route = new TownDisplayRoute { From = from, To = to, Dir = dir, Cells = cells.Take(distance - 1).ToList() };
                    foreach (var p in cells) occupied.Add(p);
                    rooms[to] = target; order.Add(to); routes.Add(route);
                    var routeCount = routes.Count;
                    if (Arrange()) return true;

                    // Extra cycle routes are only added after a complete arrangement.
                    if (routes.Count > routeCount)
                    {
                        for (var i = routes.Count - 1; i >= routeCount; i--)
                        {
                            foreach (var p in routes[i].Cells) occupied.Remove(p);
                            routes.RemoveAt(i);
                        }
                    }
                    routes.Remove(route);
                    rooms.Remove(to); order.RemoveAt(order.Count - 1);
                    foreach (var p in cells) occupied.Remove(p);
                }
                return false;
            }

            if (!Arrange()) throw new InvalidOperationException("Unable to lay out the town map.");

            var minX = occupied.Min(p => p.X) - 1;
            var minY = occupied.Min(p => p.Y) - 1;
            var layout = new TownDisplayLayout
            {
                Width = occupied.Max(p => p.X) - minX + 2,
                Height = occupied.Max(p => p.Y) - minY + 2
            };
            foreach (var pair in rooms) layout.Rooms[pair.Key] = (pair.Value.X - minX, pair.Value.Y - minY);
            foreach (var route in routes)
            {
                route.Cells = route.Cells.Select(p => (p.X - minX, p.Y - minY)).ToList();
                layout.Routes.Add(route);
            }
            return layout;
        }

        public void AttachWebTownMap(string name, MinimapSnapshot snap)
        {
            // Town now uses a real tile grid (AreaMap); MinimapSnapshot renders it directly.
            snap.TownMap = null;
            return;
            lock (_state.Sync)
            {
                var player = Find(name);
                if (player == null || player.Character.Area != AreaKind.Town) return;

                var layout = TownDisplay.Value;
                var map = new WebTownMap
                {
                    Width = layout.Width,
                    Height = layout.Height,
                    X = layout.Rooms[player.Character.TownRoom].X,
                    Y = layout.Rooms[player.Character.TownRoom].Y
                };
                var tiles = new Dictionary<(int X, int Y), MinimapTile>();
                for (var y = 0; y < map.Height; y++)
                for (var x = 0; x < map.Width; x++)
                {
                    var t = new MinimapTile { X = x, Y = y, Kind = "unknown", TownRole = "space" };
                    tiles[(x, y)] = t;
                    map.Tiles.Add(t);
                }

                var known = new Dictionary<TownRoom, MinimapTile>();
                foreach (var pair in layout.Rooms)
                {
                    var room = pair.Key;
                    var arena = room == TownRoom.Arena;
                    var area = arena ? Arena : Town;
                    int x, y;
                    if (arena) { x = Arena.StartX; y = Arena.StartY; }
                    else Town.PositionOf(room, out x, out y);

                    var current = room == player.Character.TownRoom;
                    if (!current && !HasExplored(player, area.Id, x, y)) continue;

                    MinimapTile tile;
                    if (snap.MapId == area.Id)
                    {
                        var original = snap.Tiles.FirstOrDefault(t => t.X == x && t.Y == y);
                        tile = original != null ? original.CopyForDisplay() : new MinimapTile();
                    }
                    else
                    {
                        // Remembered locations on the other town map do not expose dynamic entities.
                        tile = new MinimapTile();
                    }
                    tile.X = pair.Value.X;
                    tile.Y = pair.Value.Y;
                    tile.Explored = true;
                    tile.Kind = arena ? "arena" : AreaMap.KindName(area[x, y]);
                    tile.TownRole = "room";
                    tile.TownName = TownName(player, room);

                    var exits = new HashSet<string>(TownMoves(room).Select(e => e.Key));
                    tile.EdgeN = exits.Contains("n") ? "open" : "wall";
                    tile.EdgeE = exits.Contains("e") ? "open" : "wall";
                    tile.EdgeS = exits.Contains("s") ? "open" : "wall";
                    tile.EdgeW = exits.Contains("w") ? "open" : "wall";
                    tile.WallN = tile.EdgeN == "wall";
                    tile.WallE = tile.EdgeE == "wall";
                    tile.WallS = tile.EdgeS == "wall";
                    tile.WallW = tile.EdgeW == "wall";
                    tile.TownVertical = TownVerticalExits(room);

                    var index = map.Tiles.IndexOf(tiles[pair.Value]);
                    map.Tiles[index] = tile;
                    tiles[pair.Value] = tile;
                    known[room] = tile;
                }

                foreach (var route in layout.Routes)
                {
                    var fromKnown = known.TryGetValue(route.From, out var from);
                    var toKnown = known.TryGetValue(route.To, out var to);
                    var back = TownDisplayOpposite(route.Dir);
                    for (var i = 0; i < route.Cells.Count; i++)
                    {
                        var sides = new List<string>();
                        if (fromKnown && toKnown)
                        {
                            sides.Add(back);
                            sides.Add(route.Dir);
                        }
                        else if (fromKnown && i == 0) sides.Add(back);
                        else if (toKnown && i == route.Cells.Count - 1) sides.Add(route.Dir);
                        else continue;

                        var path = tiles[route.Cells[i]];
                        path.Kind = "floor";
                        path.TownRole = "path";
                        path.Explored = true;
                        path.Visible = (from != null && from.Visible) || (to != null && to.Visible);
                        path.TownPath = string.Join(",", sides);
                    }
                }

                snap.TownMap = map;
            }
        }
    }
}
