using System;
using System.Collections.Generic;

namespace Game.Core
{
    public enum EdgeKind
    {
        Open = 0,
        Wall = 1,
        Door = 2,
        Secret = 3
    }

    public enum DoorState
    {
        Open = 0,
        Closed = 1,
        Locked = 2
    }

    /// <summary>Visibility requirement for a tile or edge state.</summary>
    public static class SightKinds
    {
        public const string Public = "public";
        public const string TrapSight = "trapSight";
        public const string MagicSight = "magicSight";
        public const string HolySight = "holySight";
        public const string SecretSight = "secretSight";
    }

    /// <summary>A sight ability granted by a class with a detection radius (in tiles).</summary>
    public sealed class SightGrant
    {
        public string Kind { get; set; } = SightKinds.Public;
        public int Radius { get; set; } = 1;
    }

    /// <summary>Data-driven definition of a tile or edge state (trap, residue, ambush, hint).</summary>
    public sealed class TileStateDef
    {
        public string Id { get; set; } = "";
        public string Placement { get; set; } = "tile"; // "tile" or "edge"
        public bool Hazardous { get; set; }
        public string Visibility { get; set; } = SightKinds.Public;
        public string En { get; set; } = "";
        public string Zh { get; set; } = "";
        public string TriggerEn { get; set; } = "";
        public string TriggerZh { get; set; } = "";
        public string Glyph { get; set; } = "!";
        public string ColorKey { get; set; } = "map.trap";
        public int BaseDamage { get; set; }
        public string ApplyStatus { get; set; } = "";
        public bool Disarmable { get; set; }
        public int MinDepth { get; set; } = 1;
        public double Weight { get; set; } = 1.0;
    }

    /// <summary>Live instance of a state placed on a tile or edge.</summary>
    public sealed class TileStateInstance
    {
        public string Id { get; set; } = "";
        public string DefId { get; set; } = "";
        public bool Hazardous { get; set; }
        public string Visibility { get; set; } = SightKinds.Public;
        public string En { get; set; } = "";
        public string Zh { get; set; } = "";
        public string TriggerEn { get; set; } = "";
        public string TriggerZh { get; set; } = "";
        public string Glyph { get; set; } = "!";
        public string ColorKey { get; set; } = "map.trap";
        public int Damage { get; set; }
        public string ApplyStatus { get; set; } = "";
        public bool Disarmable { get; set; }
        public bool Disarmed { get; set; }
        public bool Triggered { get; set; }
        public bool Revealed { get; set; }
        public string Side { get; set; } = ""; // empty for tile state; "n","s","e","w" for edge state
    }

    /// <summary>Shared edge between two adjacent tiles (or a tile and the map boundary).</summary>
    public sealed class TileEdge
    {
        public EdgeKind Kind { get; set; } = EdgeKind.Open;
        public DoorState DoorState { get; set; } = DoorState.Closed;
        public string KeyItemId { get; set; } = "";
        public string SecretId { get; set; } = "";
        public string FrontDescEn { get; set; } = "";
        public string FrontDescZh { get; set; } = "";
        public string BackDescEn { get; set; } = "";
        public string BackDescZh { get; set; } = "";
        /// <summary>Optional temporary wall expiry (e.g. Stone Wall skill on an edge).</summary>
        public long TempWallExpiresAtMs { get; set; }
        public List<TileStateInstance> States { get; set; } = new List<TileStateInstance>();

        public bool IsPassable(bool secretDiscovered, long nowMs = 0)
        {
            if (TempWallExpiresAtMs > 0 && (nowMs == 0 || TempWallExpiresAtMs > nowMs))
            {
                return false;
            }

            switch (Kind)
            {
                case EdgeKind.Open:
                    return true;
                case EdgeKind.Door:
                    return DoorState == DoorState.Open;
                case EdgeKind.Secret:
                    return secretDiscovered;
                default:
                    return false;
            }
        }

        public string SnapshotCode(bool secretDiscovered, long nowMs = 0)
        {
            if (TempWallExpiresAtMs > 0 && (nowMs == 0 || TempWallExpiresAtMs > nowMs))
            {
                return "wall";
            }

            switch (Kind)
            {
                case EdgeKind.Open:
                    return "open";
                case EdgeKind.Door:
                    if (DoorState == DoorState.Open) return "door-open";
                    if (DoorState == DoorState.Locked) return "door-locked";
                    return "door-closed";
                case EdgeKind.Secret:
                    return secretDiscovered ? "open" : "wall";
                default:
                    return "wall";
            }
        }
    }

    /// <summary>Canonical shared-edge store for a grid map. Neighbours share the exact same TileEdge object.</summary>
    public sealed class EdgeStore
    {
        private readonly Dictionary<string, TileEdge> _edges = new Dictionary<string, TileEdge>(StringComparer.Ordinal);

        public static string CanonicalKey(int x, int y, Direction dir, out bool isFront)
        {
            switch (dir)
            {
                case Direction.North:
                    isFront = true;
                    return "H:" + x + "," + y;
                case Direction.South:
                    isFront = false;
                    return "H:" + x + "," + (y + 1);
                case Direction.West:
                    isFront = true;
                    return "V:" + x + "," + y;
                default: // East
                    isFront = false;
                    return "V:" + (x + 1) + "," + y;
            }
        }

        public TileEdge GetOrCreate(int x, int y, Direction dir, EdgeKind defaultKind = EdgeKind.Wall)
        {
            var key = CanonicalKey(x, y, dir, out _);
            if (!_edges.TryGetValue(key, out var edge))
            {
                edge = new TileEdge { Kind = defaultKind };
                _edges[key] = edge;
            }
            return edge;
        }

        public TileEdge? TryGet(int x, int y, Direction dir)
        {
            var key = CanonicalKey(x, y, dir, out _);
            return _edges.TryGetValue(key, out var edge) ? edge : null;
        }

        public void Set(int x, int y, Direction dir, TileEdge edge)
        {
            var key = CanonicalKey(x, y, dir, out _);
            _edges[key] = edge;
        }

        public IEnumerable<KeyValuePair<string, TileEdge>> All => _edges;
    }

    /// <summary>Hot-reloadable hazard & flavour density curve in content/world.json.</summary>
    public sealed class HazardDensityConfig
    {
        /// <summary>Explicit base hazard probability per walkable tile for depths 1..N (e.g. "1": 0.0, "2": 0.0, "3": 0.015, "4": 0.025).</summary>
        public Dictionary<string, double> DepthCurve { get; set; } = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
        {
            ["1"] = 0.0,
            ["2"] = 0.0,
            ["3"] = 0.015,
            ["4"] = 0.025
        };

        /// <summary>Base rate for depths above the explicit curve.</summary>
        public double DeepBaseRate { get; set; } = 0.035;
        /// <summary>Added rate per depth above 4.</summary>
        public double PerDepthRate { get; set; } = 0.012;
        /// <summary>Hard cap for hazard density even in very deep/dangerous dungeons.</summary>
        public double MaxHazardRate { get; set; } = 0.20;
        /// <summary>Edge hazard rate relative to tile hazard rate.</summary>
        public double EdgeHazardRatio { get; set; } = 0.35;
        /// <summary>Harmless flavour states (e.g. magic residue) base rate — slightly more common, can appear on shallow floors.</summary>
        public double FlavourBaseRate { get; set; } = 0.06;
        /// <summary>Damage multiplier added per depth.</summary>
        public double SeverityPerDepth { get; set; } = 0.25;

        public double HazardRateFor(int depth, double danger)
        {
            if (depth <= 0) return 0.0;
            double baseRate;
            if (DepthCurve != null && DepthCurve.TryGetValue(depth.ToString(), out var explicitRate))
            {
                baseRate = explicitRate;
            }
            else if (depth <= 2)
            {
                baseRate = 0.0;
            }
            else
            {
                baseRate = DeepBaseRate + Math.Max(0, depth - 4) * PerDepthRate;
            }

            if (baseRate <= 0.0) return 0.0;
            var scaled = baseRate * Math.Max(0.0, danger);
            return Math.Min(MaxHazardRate, scaled);
        }
    }

    /// <summary>Per-dungeon metadata including depth and danger rating in content/world.json.</summary>
    public sealed class DungeonLevelDef
    {
        public string Id { get; set; } = "dungeon:1";
        public int Depth { get; set; } = 1;
        public double Danger { get; set; } = 1.0;
        public string En { get; set; } = "";
        public string Zh { get; set; } = "";
    }

    /// <summary>Serialized visible state sent to a client ONLY when the viewer can perceive it.</summary>
    public sealed class VisibleStateSnapshot
    {
        public string Id { get; set; } = "";
        public string DefId { get; set; } = "";
        public string Name { get; set; } = "";
        public string Glyph { get; set; } = "!";
        public string ColorKey { get; set; } = "map.trap";
        public bool Hazardous { get; set; }
        public bool Disarmed { get; set; }
        public string Side { get; set; } = ""; // "" for tile, "n"/"s"/"e"/"w" for edge
    }
}
