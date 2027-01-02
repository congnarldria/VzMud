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
        /// <summary>Scenery style: city (outdoor town street), interior, arena or dungeon.</summary>
        public string SceneStyle { get; set; } = "";
        /// <summary>Stable seed from the room or tile id, used to vary procedural scenery.</summary>
        public int SceneSeed { get; set; }
        /// <summary>Room or tile key, for example town:square.</summary>
        public string SceneKey { get; set; } = "";
        /// <summary>Public scenery props for the current room or tile. Unknown prop types are removed.</summary>
        public List<ScenePropView> Scene { get; set; } = new List<ScenePropView>();
        /// <summary>Relative exits: ahead, left, right, behind, up, down. Values are the compass direction.</summary>
        public Dictionary<string, string> RelativeExits { get; set; } = new Dictionary<string, string>();
        /// <summary>Viewer tile and map, used to place skyline and distant landmarks.</summary>
        public int X { get; set; }
        public int Y { get; set; }
        public string MapId { get; set; } = "";
        public string District { get; set; } = "";
        public string DistrictName { get; set; } = "";
        /// <summary>Compass skyline features keyed by n/e/s/w.</summary>
        public Dictionary<string, string> Skyline { get; set; } = new Dictionary<string, string>();
        /// <summary>Distant outdoor landmarks visible from this tile.</summary>
        public List<FirstPersonLandmark> Landmarks { get; set; } = new List<FirstPersonLandmark>();
        /// <summary>Outdoor scenery props placed on world tiles, relative to the viewer.</summary>
        public List<FirstPersonProp> Props { get; set; } = new List<FirstPersonProp>();
    }

    public sealed class FirstPersonProp
    {
        public string Type { get; set; } = "";
        public int Dx { get; set; }
        public int Dy { get; set; }
        public string Color { get; set; } = "";
        public string Near { get; set; } = "";
    }

    public sealed class FirstPersonLandmark
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public int Dx { get; set; }
        public int Dy { get; set; }
        public int Dist { get; set; }
        public string Kind { get; set; } = "";
    }

    public sealed class ScenePropView
    {
        public string Type { get; set; } = "";
        public string Pos { get; set; } = "ahead";
        public string Color { get; set; } = "";
        public string Color2 { get; set; } = "";
        /// <summary>Entity id drawn next to this prop, or empty.</summary>
        public string Near { get; set; } = "";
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
        public string District { get; set; } = "";
        public string BuildingId { get; set; } = "";
        public string Facade { get; set; } = "";
        public string FrontBuilding { get; set; } = "";
        public string LeftBuilding { get; set; } = "";
        public string RightBuilding { get; set; } = "";
        public string BackBuilding { get; set; } = "";
        /// <summary>Nearest building or wall façade to the left, even across open plaza tiles.</summary>
        public string LeftFacade { get; set; } = "";
        public string RightFacade { get; set; } = "";
        public string FrontFacade { get; set; } = "";
        public int LeftFacadeSteps { get; set; }
        public int RightFacadeSteps { get; set; }
        public int FrontFacadeSteps { get; set; }
        public string ObjectProp { get; set; } = "";
        public string ObjectName { get; set; } = "";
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
