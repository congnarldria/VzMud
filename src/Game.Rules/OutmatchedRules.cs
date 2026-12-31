using System;

namespace Game.Core
{
    public static class OutmatchedRules
    {
        public static bool IsOutmatched(OutmatchedConfig? cfg, int attackerLevel, int attackerPower,
            int attack, int defenderLevel, int defenderPower, int defense)
        {
            cfg = cfg ?? new OutmatchedConfig();
            if (!cfg.Enabled) return false;

            var al = Math.Max(1, attackerLevel);
            var dl = Math.Max(1, defenderLevel);
            var ap = attackerPower > 0 ? attackerPower : al;
            var dp = defenderPower > 0 ? defenderPower : dl;

            if (cfg.LevelDifference > 0 && (long)dl - al >= cfg.LevelDifference)
                return true;
            if (cfg.PowerRatio > 0 && dp > ap && dp >= (double)ap * cfg.PowerRatio)
                return true;
            if (cfg.DefenseRatio > 0 && attack < defense &&
                defense >= (double)Math.Max(1, attack) * cfg.DefenseRatio)
                return true;
            return false;
        }

        public static bool IsOutmatched(BattleState battle, BattleUnit attacker, BattleUnit defender)
        {
            if (attacker == null || defender == null || ReferenceEquals(attacker, defender)) return false;
            return IsOutmatched(battle.Outmatched, attacker.Level, attacker.Power, attacker.Atk,
                defender.Level, defender.Power, defender.Def);
        }
    }
}
