using System.Collections.Generic;

namespace Game.Core
{
    /// <summary>
    /// Server-computed first-person grid view. Only contains what the viewer may know:
    /// undiscovered secret passages are reported as plain walls and hidden tile states are omitted.
    /// Coordinates are relative to the viewer: Depth grows forward, Lateral is negative to the left.
    /// </summary>
    public sealed class FirstPersonView
    {
        /// <summary>"grid" for tile maps drawn in perspective, "room" for non-grid rooms drawn as a room with doorways.</summary>
        public string Mode { get; set; } = "grid";
        public string Area { get; set; } = "";
        public string Facing { get; set; } = "n";
        public string FacingName { get; set; } = "";
        public int Depth { get; set; } = 4;
        /// <summary>Increments whenever the viewer bumps into a wall; the client flashes on change.</summary>
        public int Bump { get; set; }
        public List<FirstPersonCell> Cells { get; set; } = new List<FirstPersonCell>();
        /// <summary>Room mode: edges of the room walls relative to the facing (ahead, left, right, behind).</summary>
        public Dictionary<string, string> RoomWalls { get; set; } = new Dictionary<string, string>();
        public Dictionary<string, string> RoomLabels { get; set; } = new Dictionary<string, string>();
        public List<FirstPersonMarker> RoomMarkers { get; set; } = new List<FirstPersonMarker>();
        public string Floor { get; set; } = "";
    }

    public sealed class FirstPersonCell
    {
        public int Depth { get; set; }
        public int Lateral { get; set; }
        /// <summary>Edge codes: open, wall, door-open, door-closed, door-locked, secret.</summary>
        public string Front { get; set; } = "wall";
        public string Left { get; set; } = "wall";
        public string Right { get; set; } = "wall";
        public string Back { get; set; } = "open";
        public string Floor { get; set; } = "floor";
        public List<FirstPersonMarker> Markers { get; set; } = new List<FirstPersonMarker>();
    }

    public sealed class FirstPersonMarker
    {
        /// <summary>Web entity reference for the action panel; empty for non-interactive markers such as traps.</summary>
        public string Ref { get; set; } = "";
        /// <summary>monster, npc, player, chest, corpse, item, gold, trap, stairs.</summary>
        public string Type { get; set; } = "";
        public string Label { get; set; } = "";
        /// <summary>For traps on an edge: n, e, s, w.</summary>
        public string Side { get; set; } = "";
    }
}
