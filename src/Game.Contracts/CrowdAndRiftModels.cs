using System;
using System.Collections.Generic;

namespace Game.Core
{
    public sealed class CrowdingConfig
    {
        public int CrowdedBodyThreshold { get; set; } = 4;
        public int VeryCrowdedBodyThreshold { get; set; } = 10;
        public double CrowdedMalus { get; set; } = 0.08;
        public double VeryCrowdedMalus { get; set; } = 0.25;
    }

    public sealed class AntiCrowdConfig
    {
        public double ParticipationXpShare { get; set; } = 0.20;
        public int ReinforcementPlayerThreshold { get; set; } = 8;
        public int ReinforcementCooldownMs { get; set; } = 60000;
        public int AggregateMinCount { get; set; } = 3;
    }

    public sealed class SpatialRiftConfig
    {
        public int RollingWindowMs { get; set; } = 6000;
        // Calibrated to the sustained six-second output of a fully geared level-60 attacker.
        // See docs/spatial-rifts.md. No level gate: every source of recorded damage counts.
        public int BaseOverloadThreshold { get; set; } = 2000;
        public int PerDepthThreshold { get; set; } = 0;
        public int RiftTickMs { get; set; } = 4000;
        public double BaseMaxHpDamageFraction { get; set; } = 0.08;
        public int BaseDurationMs { get; set; } = 15000;
        public int Radius1SizeThreshold { get; set; } = 2;
        public int Radius2SizeThreshold { get; set; } = 4;
        public double Distance1Falloff { get; set; } = 0.60;
        public double Distance2Falloff { get; set; } = 0.35;
        public double SpreadChanceAtExtreme { get; set; } = 0.15;
    }

    public sealed class TileDamageSample
    {
        public long AtMs { get; set; }
        public int Amount { get; set; }
    }

    public sealed class SpatialRiftState
    {
        public int CenterX { get; set; }
        public int CenterY { get; set; }
        public int Size { get; set; } = 1;
        public long CreatedAtMs { get; set; }
        public long ExpiresAtMs { get; set; }
        public long LastOverloadMs { get; set; }
        public long? LastDamageMs { get; set; }

        public int Radius(SpatialRiftConfig cfg)
        {
            if (Size >= cfg.Radius2SizeThreshold) return 2;
            if (Size >= cfg.Radius1SizeThreshold) return 1;
            return 0;
        }
    }
}
