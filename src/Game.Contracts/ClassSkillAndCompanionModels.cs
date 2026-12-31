using System;
using System.Collections.Generic;

namespace Game.Core
{
    public sealed class ClassSkillDef
    {
        public string Id { get; set; } = "";
        public string Category { get; set; } = "combat"; // combat, passive, sensing, spatial, upgrade, rift, companion, utility, mystery
        public string En { get; set; } = "";
        public string Zh { get; set; } = "";
        /// <summary>Player-facing qualitative description (or cryptic text for mystery skills before reveal).</summary>
        public string DescEn { get; set; } = "";
        public string DescZh { get; set; } = "";
        public bool IsMystery { get; set; }
        public string MysteryTrigger { get; set; } = ""; // e.g. "large-rift", "secret-wall", "rare-status", "deep-floor"
        public string RevealedDescEn { get; set; } = "";
        public string RevealedDescZh { get; set; } = "";
        public string RevealMsgEn { get; set; } = "";
        public string RevealMsgZh { get; set; } = "";
        public int BaseXpCost { get; set; } = 25;
        public int XpCostPerLevel { get; set; } = 20;
        public int GoldCost { get; set; } = 10;
        public int ManaCost { get; set; }
        public int CooldownMs { get; set; }
        public List<string> Tags { get; set; } = new List<string>();
        public int DurationMs { get; set; }
        public List<string> AllowedTimeWindows { get; set; } = new List<string>();
        public SkillCastFlavour Flavour { get; set; } = new SkillCastFlavour();
    }

    public sealed class ClassSkillSlot
    {
        public string SkillId { get; set; } = "";
        public int UnlockLevel { get; set; } = 1;
        public string TrainerId { get; set; } = "";
        public int MaxLevel { get; set; } = 3;
        public string RequiredRank { get; set; } = "master"; // apprentice..legend
        /// <summary>home (natural talent), related (learned), or foreign (clumsy).</summary>
        public string Affinity { get; set; } = "home";
    }

    public sealed class ClassSkillCatalog
    {
        public List<ClassSkillDef> Skills { get; set; } = new List<ClassSkillDef>();

        public ClassSkillDef? Find(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return null;
            for (var i = 0; i < Skills.Count; i++)
            {
                if (string.Equals(Skills[i].Id, id, StringComparison.OrdinalIgnoreCase)) return Skills[i];
            }
            return null;
        }

        public static ClassSkillCatalog CreateDefault() => new ClassSkillCatalog();
    }

    public sealed class NpcRankDef
    {
        public string Id { get; set; } = "";
        public int Order { get; set; }
        public string En { get; set; } = "";
        public string Zh { get; set; } = "";
        public int MaxTrainLevel { get; set; } = 3;
        public bool CanGrantNpcClass { get; set; }
    }

    public sealed class DistributedNpcPlacement
    {
        public string NpcId { get; set; } = "";
        public string Profession { get; set; } = "";
        public string RankId { get; set; } = "";
        public string GrantsClassId { get; set; } = "";
        public string NationId { get; set; } = "";
        public string RegionId { get; set; } = "";
        public int X { get; set; }
        public int Y { get; set; }
    }

    public sealed class CompanionInstance
    {
        public string Id { get; set; } = "";
        public string OwnerName { get; set; } = "";
        public string Kind { get; set; } = "summon"; // summon, pet, undead
        public string En { get; set; } = "";
        public string Zh { get; set; } = "";
        public int Hp { get; set; } = 20;
        public int MaxHp { get; set; } = 20;
        public int Atk { get; set; } = 5;
        public int X { get; set; }
        public int Y { get; set; }
        public AreaKind Area { get; set; } = AreaKind.Town;
        public long ExpiresAtMs { get; set; }
    }
}
