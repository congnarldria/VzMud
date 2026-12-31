using System;
using System.Collections.Generic;

namespace Game.Core
{
    public sealed class AffiliationDef
    {
        public string Id { get; set; } = "";
        public string Kind { get; set; } = "faction"; // "faction" or "nation"
        public string En { get; set; } = "";
        public string Zh { get; set; } = "";
        public string NpcId { get; set; } = "";
        public string DescEn { get; set; } = "";
        public string DescZh { get; set; } = "";
    }

    public sealed class PlayerGuild
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string LeaderName { get; set; } = "";
        public List<string> Members { get; set; } = new List<string>();
        public List<string> PendingInvites { get; set; } = new List<string>();
    }

    /// <summary>Short-lived dynamic trace left on a tile when players or monsters pass. Never saved in map memory.</summary>
    public sealed class TileTrace
    {
        public long AtMs { get; set; }
        public string ActorKind { get; set; } = "player"; // "player" or "monster"
        public string ClassOrSpecies { get; set; } = "";
        public string Direction { get; set; } = "e";
        public int Count { get; set; } = 1;
        public bool Wounded { get; set; }
        public int Level { get; set; } = 1;
        public string FactionId { get; set; } = "";
    }

    /// <summary>Data-driven tier definition for sensing/information skills.</summary>
    public sealed class SensingTierDef
    {
        public int MinLevel { get; set; } = 1;
        public List<string> Reveals { get; set; } = new List<string>();
    }

    public sealed class SensingSkillDef
    {
        public string Id { get; set; } = "";
        public string En { get; set; } = "";
        public string Zh { get; set; } = "";
        public string DescEn { get; set; } = "";
        public string DescZh { get; set; } = "";
        public bool Passive { get; set; } = true;
        public int ManaCost { get; set; }
        public int CooldownMs { get; set; }
        public int DurationMs { get; set; }
        public int BaseRadius { get; set; } = 1;
        public double ResistChance { get; set; } = 0.25;
        public bool NotifyTargetWatched { get; set; } = true;
        public List<SensingTierDef> Tiers { get; set; } = new List<SensingTierDef>();
    }

    public sealed class ActiveSenseBuff
    {
        public string SkillId { get; set; } = "";
        public string TargetPlayer { get; set; } = "";
        public int SkillLevel { get; set; } = 1;
        public long ExpiresAtMs { get; set; }
    }
}
