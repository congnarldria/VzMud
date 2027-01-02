using System.Collections.Generic;

namespace Game.Core
{
    /// <summary>給未來 Unity 客戶端畫小地圖用的結構化快照。全部由伺服器計算。</summary>
    public sealed class MinimapSnapshot
    {
        public int Protocol { get; set; } = 1;
        public string PlayerName { get; set; } = "";
        public string Area { get; set; } = "town";
        public string MapId { get; set; } = "town";
        public string TownRoom { get; set; } = "";
        public int Width { get; set; }
        public int Height { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
        public string Facing { get; set; } = "N";
        public List<MinimapTile> Tiles { get; set; } = new List<MinimapTile>();
        public WebTownMap? TownMap { get; set; }
        public List<PartyMemberSnapshot> Party { get; set; } = new List<PartyMemberSnapshot>();
        public List<OccupantSnapshot> Occupants { get; set; } = new List<OccupantSnapshot>();
        public List<EntitySnapshot> Entities { get; set; } = new List<EntitySnapshot>();
        public BattleSnapshot? Battle { get; set; }
        public int Hp { get; set; }
        public int MaxHp { get; set; }
        public int Gold { get; set; }
        public string Mode { get; set; } = "Manual";
        public List<string> OnlinePlayers { get; set; } = new List<string>();
    }

    public sealed class MinimapTile
    {
        public int X { get; set; }
        public int Y { get; set; }
        public string Kind { get; set; } = "unknown";
        public bool Explored { get; set; }
        public bool Visible { get; set; }
        public bool HasMonster { get; set; }
        public bool HasChest { get; set; }
        public bool HasLoot { get; set; }
        public int OccupantCount { get; set; }
        public int Depth { get; set; }
        public string EntityType { get; set; } = "";
        public int MonsterCount { get; set; }
        public int NpcCount { get; set; }
        public int PlayerCount { get; set; }
        public int PartyCount { get; set; }
        public int ChestCount { get; set; }
        public string EntitySummary { get; set; } = "";
        public string EffectGlyph { get; set; } = "";
        public string EffectColor { get; set; } = "";
        public string EffectName { get; set; } = "";
        public bool WallN { get; set; }
        public bool WallS { get; set; }
        public bool WallE { get; set; }
        public bool WallW { get; set; }
        public string EdgeN { get; set; } = "open";
        public string EdgeS { get; set; } = "open";
        public string EdgeE { get; set; } = "open";
        public string EdgeW { get; set; } = "open";
        public List<VisibleStateSnapshot> VisibleStates { get; set; } = new List<VisibleStateSnapshot>();
        public string SensedBy { get; set; } = "";
        public string TownRole { get; set; } = "";
        public string TownName { get; set; } = "";
        public string TownPath { get; set; } = "";
        public List<string> TownVertical { get; set; } = new List<string>();
        public MinimapTile CopyForDisplay() => (MinimapTile)MemberwiseClone();
    }

    public sealed class WebTownMap
    {
        public int Width { get; set; }
        public int Height { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
        public List<MinimapTile> Tiles { get; set; } = new List<MinimapTile>();
    }

    public sealed class PartyMemberSnapshot
    {
        public string Name { get; set; } = "";
        public int Hp { get; set; }
        public int MaxHp { get; set; }
        public bool Leader { get; set; }
        public bool Online { get; set; }
    }

    public sealed class OccupantSnapshot
    {
        public bool IsAfk { get; set; }
        public bool IsLinkDead { get; set; }
        public bool IsPassingThrough { get; set; }
        public string StatusTag { get; set; } = "";
        public string Name { get; set; } = "";
        public int X { get; set; }
        public int Y { get; set; }
        public string Facing { get; set; } = "N";
        public string EntityType { get; set; } = "player";
    }

    public sealed class EntitySnapshot
    {
        public string Name { get; set; } = "";
        public string Id { get; set; } = "";
        public string EntityType { get; set; } = "";
        public int X { get; set; }
        public int Y { get; set; }
    }

    public sealed class BattleSnapshot
    {
        public int Width { get; set; }
        public int Height { get; set; }
        public string Phase { get; set; } = "";
        public int Turn { get; set; }
        public bool IsArena { get; set; }
        public List<BattleUnitSnapshot> Units { get; set; } = new List<BattleUnitSnapshot>();
        public List<BattleCellSnapshot> Blocked { get; set; } = new List<BattleCellSnapshot>();
    }

    public sealed class BattleUnitSnapshot
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Glyph { get; set; } = "";
        public string Side { get; set; } = "";
        public int X { get; set; }
        public int Y { get; set; }
        public int Hp { get; set; }
        public int MaxHp { get; set; }
        public bool Acted { get; set; }
        public string? Owner { get; set; }
        public string EntityType { get; set; } = "player";
        public string TargetId { get; set; } = "";
    }

    public sealed class BattleCellSnapshot
    {
        public int X { get; set; }
        public int Y { get; set; }
    }
}
