using System;
using System.Collections.Generic;
using System.Text;

namespace Game.Core
{
    /// <summary>Mutable fight values a skill can change. Smoke tests use this without a full battle.</summary>
    public sealed class SkillContext
    {
        public Random Rng { get; set; } = new Random(1);
        public bool Force { get; set; }
        public long NowMs { get; set; }
        public int Hp { get; set; } = 20;
        public int MaxHp { get; set; } = 20;
        public int TargetHp { get; set; } = 20;
        public int Shield { get; set; }
        public int Mana { get; set; } = 10;
        public int Gold { get; set; }
        public int Xp { get; set; }
        public int Loot { get; set; }
        public int ExtraAttacks { get; set; }
        public int Reflect { get; set; }
        public bool Dodged { get; set; }
        public bool Teleported { get; set; }
        public int Summons { get; set; }
        public string Cosmetic { get; set; } = "";
        public List<ActiveStatus> Statuses { get; set; } = new List<ActiveStatus>();
        public Dictionary<string, long> Cooldowns { get; set; } = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        public StringBuilder Log { get; set; } = new StringBuilder();
        public bool CannotDamageTarget { get; set; }

        public static SkillContext Smoke()
        {
            return new SkillContext { Force = true, Rng = new Random(7), Hp = 8, MaxHp = 20, TargetHp = 16 };
        }
    }

    /// <summary>Runs data-driven anomaly skills. Every listed effect changes context state.</summary>
    public static class SkillEngine
    {
        public static bool Execute(SkillDef skill, SkillContext ctx)
        {
            if (skill == null || ctx == null)
            {
                return false;
            }

            long ready;
            if (!ctx.Force && skill.CooldownMs > 0 && ctx.Cooldowns.TryGetValue(skill.Id, out ready) && ctx.NowMs < ready)
            {
                return false;
            }

            if (!ctx.Force && ctx.Rng.NextDouble() >= skill.Chance)
            {
                return false;
            }

            var mag = Math.Max(0, skill.Magnitude);
            var amount = Math.Max(1, (int)Math.Round(mag));
            switch ((skill.Effect ?? "").Trim())
            {
                case "damage":
                case "summon":
                case "chain":
                case "area":
                case "extraAttack":
                    if (!ctx.CannotDamageTarget) ctx.TargetHp = Math.Max(0, ctx.TargetHp - amount);
                    if (skill.Effect == "summon") ctx.Summons++;
                    if (skill.Effect == "extraAttack") ctx.ExtraAttacks++;
                    break;
                case "heal":
                case "lifesteal":
                    if (ctx.CannotDamageTarget && skill.Effect == "lifesteal") break;
                    ctx.Hp = Math.Min(ctx.MaxHp, ctx.Hp + amount);
                    if (skill.Effect == "lifesteal")
                    {
                        ctx.TargetHp = Math.Max(0, ctx.TargetHp - Math.Max(1, amount / 2));
                    }
                    break;
                case "shield":
                    ctx.Shield += amount;
                    break;
                case "buff":
                case "debuff":
                case "status":
                    ctx.Statuses.Add(new ActiveStatus
                    {
                        Id = string.IsNullOrWhiteSpace(skill.StatusId) ? skill.Effect : skill.StatusId,
                        Stacks = 1,
                        ExpiresAtMs = skill.DurationMs > 0 ? ctx.NowMs + skill.DurationMs : 0
                    });
                    break;
                case "gold":
                case "loot":
                    ctx.Gold += amount;
                    if (skill.Effect == "loot") ctx.Loot += 1;
                    break;
                case "xp":
                    ctx.Xp += amount;
                    break;
                case "teleport":
                    ctx.Teleported = true;
                    break;
                case "reflect":
                    if (ctx.CannotDamageTarget) break;
                    ctx.Reflect += amount;
                    ctx.TargetHp = Math.Max(0, ctx.TargetHp - Math.Max(1, amount / 2));
                    break;
                case "dodge":
                    ctx.Dodged = true;
                    break;
                case "mana":
                    ctx.Mana += amount;
                    break;
                case "cosmetic":
                    ctx.Cosmetic = skill.En;
                    break;
                default:
                    return false;
            }

            if (skill.CooldownMs > 0)
            {
                ctx.Cooldowns[skill.Id] = ctx.NowMs + skill.CooldownMs;
            }

            ctx.Log.Append(skill.En).Append(' ');
            return true;
        }

        public static int RunTrigger(IList<string>? skillIds, string trigger, SkillContext ctx)
        {
            if (skillIds == null || ctx == null)
            {
                return 0;
            }

            var fired = 0;
            for (var i = 0; i < skillIds.Count; i++)
            {
                var skill = EffectCatalog.Skills.Find(skillIds[i]);
                if (skill == null || !string.Equals(skill.Trigger, trigger, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (Execute(skill, ctx))
                {
                    fired++;
                }
            }

            return fired;
        }
    }
}
