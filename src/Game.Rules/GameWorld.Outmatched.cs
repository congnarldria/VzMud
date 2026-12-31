using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Core
{
    public sealed partial class GameWorld
    {
        private OutmatchedConfig Outmatched => Content.World?.Outmatched ?? new OutmatchedConfig();

        private int SpawnLevel(MonsterSpawn m)
        {
            var t = Content.FindTemplate(m.TemplateId);
            if (m.Level > 0) return m.Level;
            if (t != null && t.Level > 0) return t.Level;
            return Math.Max(1, m.Depth);
        }

        private int SpawnPower(MonsterSpawn m)
        {
            var t = Content.FindTemplate(m.TemplateId);
            if (t != null && t.Power > 0)
                return t.Level > 0 ? Math.Max(1, t.Power + SpawnLevel(m) - t.Level) : t.Power;
            return SpawnLevel(m);
        }

        private void RefreshCombatLevels(BattleState battle)
        {
            battle.Outmatched = Outmatched;
            foreach (var u in battle.Units)
            {
                if (!u.IsMonster)
                {
                    var p = u.OwnerPlayerName != null ? Find(u.OwnerPlayerName) : null;
                    if (p != null)
                    {
                        u.Level = Math.Max(1, p.Character.Level);
                        u.Power = u.Level;
                    }
                }
                else
                {
                    var t = Content.FindTemplate(u.TemplateId);
                    if (u.Level <= 0)
                    {
                        u.Level = t != null && t.Level > 0 ? t.Level : Math.Max(1, battle.Depth);
                    }
                    else if (t != null && t.Level > 0 && !string.IsNullOrEmpty(u.PlacementId))
                    {
                        // Placed creatures follow their template when content is reloaded.
                        u.Level = t.Level;
                    }
                    u.Power = t != null && t.Power > 0
                        ? (t.Level > 0 ? Math.Max(1, t.Power + u.Level - t.Level) : t.Power)
                        : u.Level;
                }
            }
        }

        private static string SpawnLabel(MonsterSpawn m, string lang)
        {
            var name = Loc.IsChinese(lang) && !string.IsNullOrWhiteSpace(m.ZhName) ? m.ZhName : m.Name;
            return EntityLabel.Format(name, m.TemplateId, 1, 1);
        }

        private static string OutmatchedMessage(string lang, PlayerState? viewer, BattleUnit attacker, BattleUnit defender)
        {
            var a = BattleEngine.Display(attacker, lang);
            var d = BattleEngine.Display(defender, lang);
            if (viewer != null && !attacker.IsMonster &&
                string.Equals(attacker.OwnerPlayerName, viewer.Name, StringComparison.OrdinalIgnoreCase))
                return Loc.F(lang, "battle.outmatched.self", a, d);
            if (viewer != null && !defender.IsMonster &&
                string.Equals(defender.OwnerPlayerName, viewer.Name, StringComparison.OrdinalIgnoreCase))
                return Loc.F(lang, "battle.outmatched.target", a, d);
            return Loc.F(lang, "battle.outmatched.other", a, d);
        }

        private SkillContext CombatSkillContext(BattleState battle, BattleUnit unit, PlayerState? player, BattleUnit other)
        {
            RefreshCombatLevels(battle);
            var ctx = SkillContextFor(unit, player, other);
            if (other != null && OutmatchedRules.IsOutmatched(battle, unit, other))
                ctx.CannotDamageTarget = true;
            return ctx;
        }
        private int _attributedRiftPower;

        private int ContributorPower(string id)
        {
            if (id.StartsWith("player:", StringComparison.Ordinal))
            {
                var p = Find(id.Substring("player:".Length));
                return p != null ? Math.Max(1, p.Character.Level) : 0;
            }
            if (id.StartsWith("battle:", StringComparison.Ordinal))
            {
                foreach (var battle in _state.Battles.Values)
                {
                    var prefix = "battle:" + battle.Id + ":";
                    if (!id.StartsWith(prefix, StringComparison.Ordinal)) continue;
                    var unit = battle.FindUnit(id.Substring(prefix.Length));
                    if (unit != null)
                    {
                        RefreshCombatLevels(battle);
                        return Math.Max(1, unit.Power > 0 ? unit.Power : unit.Level);
                    }
                }
            }
            return 0;
        }

        private bool SpatialSource(ActiveTileEffect eff, out int level, out int attack)
        {
            var caster = string.IsNullOrEmpty(eff.Caster) ? null : Find(eff.Caster);
            level = eff.CasterLevel;
            attack = eff.CasterAttack;
            if (level <= 0 && caster != null)
            {
                level = Math.Max(1, caster.Character.Level);
                attack = Math.Max(1, caster.Character.TotalAtk);
            }
            return level > 0;
        }

        private bool SpatialOutmatchedBySpawn(ActiveTileEffect eff, MonsterSpawn target)
        {
            if (!SpatialSource(eff, out var level, out var attack)) return false;
            return OutmatchedRules.IsOutmatched(Outmatched, level, level, attack,
                SpawnLevel(target), SpawnPower(target), target.Def);
        }

        private bool SpatialOutmatchedByPlayer(ActiveTileEffect eff, PlayerState target)
        {
            if (string.Equals(eff.Caster, target.Name, StringComparison.OrdinalIgnoreCase)) return false;
            if (!SpatialSource(eff, out var level, out var attack)) return false;
            var c = target.Character;
            return OutmatchedRules.IsOutmatched(Outmatched, level, level, attack,
                c.Level, c.Level, c.TotalDef);
        }

        private bool RiftOutmatched(SpatialRiftState? rift, int level, int power)
        {
            var cfg = Outmatched;
            if (rift == null || rift.SourcePower <= 0 || !cfg.Enabled || !cfg.ApplyToRifts) return false;
            // Rifts deal a percentage of maximum HP; only compare their source power.
            var dl = Math.Max(1, level);
            var dp = power > 0 ? power : dl;
            if (cfg.LevelDifference > 0 && (long)dl - rift.SourcePower >= cfg.LevelDifference) return true;
            if (cfg.PowerRatio > 0 && dp > rift.SourcePower && dp >= (double)rift.SourcePower * cfg.PowerRatio) return true;
            return false;
        }

        private static string RiftNoDamageMessage(PlayerState p)
        {
            return ColorMarkup.Wrap("map.rift", Loc.IsChinese(Lang(p))
                ? "空間裂縫的力量對你毫無作用。"
                : "The Spatial Rift doesn't even scratch you.");
        }

    }
}
