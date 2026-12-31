using System;
using System.Collections.Generic;

namespace Game.Core
{
    /// <summary>6-line bilingual skill cast flavour (caster / room / target x success / failure), hot-reloadable.</summary>
    public sealed class SkillCastFlavour
    {
        public string CasterOkEn { get; set; } = "";
        public string CasterOkZh { get; set; } = "";
        public string RoomOkEn { get; set; } = "";
        public string RoomOkZh { get; set; } = "";
        public string TargetOkEn { get; set; } = "";
        public string TargetOkZh { get; set; } = "";
        public string CasterFailEn { get; set; } = "";
        public string CasterFailZh { get; set; } = "";
        public string RoomFailEn { get; set; } = "";
        public string RoomFailZh { get; set; } = "";
        public string TargetFailEn { get; set; } = "";
        public string TargetFailZh { get; set; } = "";

        public bool IsComplete()
        {
            return !string.IsNullOrWhiteSpace(CasterOkEn) && !string.IsNullOrWhiteSpace(CasterOkZh) &&
                   !string.IsNullOrWhiteSpace(RoomOkEn) && !string.IsNullOrWhiteSpace(RoomOkZh) &&
                   !string.IsNullOrWhiteSpace(TargetOkEn) && !string.IsNullOrWhiteSpace(TargetOkZh) &&
                   !string.IsNullOrWhiteSpace(CasterFailEn) && !string.IsNullOrWhiteSpace(CasterFailZh) &&
                   !string.IsNullOrWhiteSpace(RoomFailEn) && !string.IsNullOrWhiteSpace(RoomFailZh) &&
                   !string.IsNullOrWhiteSpace(TargetFailEn) && !string.IsNullOrWhiteSpace(TargetFailZh);
        }
    }

    public sealed class CastOutcomeConfig
    {
        public double FailureManaRefundRatio { get; set; } = 0.50;
        public double InsightBonusPerStack { get; set; } = 0.06;
        public double InsightMaxBonus { get; set; } = 0.30;
        public double FailureLuckySideEffectChance { get; set; } = 0.20;
        public double BacklashSelfDamageFraction { get; set; } = 0.10;
        public double BacklashManaBurnFraction { get; set; } = 0.25;
    }

    public sealed class QuirkyStatusDef
    {
        public string Id { get; set; } = "";
        public string En { get; set; } = "";
        public string Zh { get; set; } = "";
        public string DescEn { get; set; } = "";
        public string DescZh { get; set; } = "";
        public string ColorKey { get; set; } = "anomaly";
        public int DefaultDurationMs { get; set; } = 45000;
        public bool Rare { get; set; } = true;
    }

    public sealed class QuirkyStatusCatalog
    {
        public List<QuirkyStatusDef> Statuses { get; set; } = new List<QuirkyStatusDef>();

        public QuirkyStatusDef? Find(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return null;
            for (var i = 0; i < Statuses.Count; i++)
                if (string.Equals(Statuses[i].Id, id, StringComparison.OrdinalIgnoreCase)) return Statuses[i];
            return null;
        }

        public static QuirkyStatusCatalog CreateDefault() => new QuirkyStatusCatalog();
    }
}
