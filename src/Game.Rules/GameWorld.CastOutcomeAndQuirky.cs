using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Core
{
    public sealed partial class GameWorld
    {
        // =====================================================================
        // 3-Perspective Bilingual Skill Flavour Rendering ($n / $N)
        // =====================================================================

        public static string RenderFlavourLine(SkillCastFlavour? flavour, string perspective, bool succeeded, string lang, string casterLabel, string targetLabel)
        {
            if (flavour == null) return "";
            var zh = Loc.IsChinese(lang);
            string raw;
            if (perspective == "caster")
                raw = succeeded ? (zh ? flavour.CasterOkZh : flavour.CasterOkEn) : (zh ? flavour.CasterFailZh : flavour.CasterFailEn);
            else if (perspective == "target")
                raw = succeeded ? (zh ? flavour.TargetOkZh : flavour.TargetOkEn) : (zh ? flavour.TargetFailZh : flavour.TargetFailEn);
            else
                raw = succeeded ? (zh ? flavour.RoomOkZh : flavour.RoomOkEn) : (zh ? flavour.RoomFailZh : flavour.RoomFailEn);

            var color = succeeded ? "positive" : "dim";
            var text = (raw ?? "").Replace("$n", casterLabel).Replace("$N", string.IsNullOrEmpty(targetLabel) ? (zh ? "前方" : "the air") : targetLabel);
            return ColorMarkup.Wrap(color, text);
        }

        // =====================================================================
        // Skill Success + Insight Pity Stack + Consolation vs Evil/Mighty Backlash
        // =====================================================================

        public double ComputeSkillSuccessWithInsight(Character ch, string skillId)
        {
            var cfg = _state.Content.World?.CastOutcome ?? new CastOutcomeConfig();
            var baseRate = ComputeSkillSuccessChance(ch, skillId);
            ch.SkillInsightStacks.TryGetValue(skillId, out var stacks);
            var bonus = Math.Min(cfg.InsightMaxBonus, Math.Max(0, stacks) * cfg.InsightBonusPerStack);
            return Math.Min(0.99, baseRate + bonus);
        }

        public bool ResolveSkillCastOutcome(
            CommandResult result,
            PlayerState caster,
            string skillId,
            int manaCost,
            IList<string>? tags,
            SkillCastFlavour? flavour,
            string targetName = "",
            bool? forceSuccess = null)
        {
            var cfg = _state.Content.World?.CastOutcome ?? new CastOutcomeConfig();
            var lang = Lang(caster);
            var zh = Loc.IsChinese(lang);
            var ch = caster.Character;
            var chance = ComputeSkillSuccessWithInsight(ch, skillId);
            var succeeded = forceSuccess ?? (_state.Rng.NextDouble() < chance);

            var isEvil = tags != null && tags.Any(t => string.Equals(t, "evil", StringComparison.OrdinalIgnoreCase));
            var isMighty = tags != null && tags.Any(t => string.Equals(t, "mighty", StringComparison.OrdinalIgnoreCase));
            var casterLabel = EntityLabel.Player(caster.Name);
            var targetLabel = string.IsNullOrWhiteSpace(targetName) ? "" : targetName;

            if (succeeded)
            {
                ch.SkillInsightStacks[skillId] = 0;
                if (flavour != null)
                {
                    result.Add(caster.Name, RenderFlavourLine(flavour, "caster", true, lang, casterLabel, targetLabel), MessageScope.Self);
                    result.Add(caster.Name, RenderFlavourLine(flavour, "room", true, lang, casterLabel, targetLabel), MessageScope.OthersOnTile);
                    if (!string.IsNullOrWhiteSpace(targetName) && Find(targetName) != null)
                        result.Add(targetName, RenderFlavourLine(flavour, "target", true, lang, casterLabel, targetLabel), MessageScope.Self);
                }
                return true;
            }

            // Cast FAILED!
            if (flavour != null)
            {
                result.Add(caster.Name, RenderFlavourLine(flavour, "caster", false, lang, casterLabel, targetLabel), MessageScope.Self);
                result.Add(caster.Name, RenderFlavourLine(flavour, "room", false, lang, casterLabel, targetLabel), MessageScope.OthersOnTile);
                if (!string.IsNullOrWhiteSpace(targetName) && Find(targetName) != null)
                    result.Add(targetName, RenderFlavourLine(flavour, "target", false, lang, casterLabel, targetLabel), MessageScope.Self);
            }

            if (isEvil || isMighty)
            {
                // Backlash penalty (never relocates, never causes XP/level loss outside normal death!)
                var selfDmg = Math.Max(1, (int)Math.Round(ch.MaxHp * cfg.BacklashSelfDamageFraction * (isMighty ? 1.4 : 1.0)));
                var manaBurn = Math.Max(1, (int)Math.Round(ch.MaxMana * cfg.BacklashManaBurnFraction));
                ch.Hp = Math.Max(1, ch.Hp - selfDmg);
                ch.Mana = Math.Max(0, ch.Mana - manaBurn);
                ApplyQuirkyStatus(caster, "cursed-luck");
                result.Add(caster.Name, ColorMarkup.Wrap("error", zh
                    ? "失控的反噬之力震傷了你的身軀與魔力！"
                    : "Violent backlash jolts your body and drains your mana!"));
                return false;
            }

            // Normal skill failure -> consolation rewards!
            // 1. Partial mana refund
            if (manaCost > 0)
            {
                var refund = Math.Max(1, (int)Math.Round(manaCost * cfg.FailureManaRefundRatio));
                ch.Mana = Math.Min(ch.MaxMana, ch.Mana + refund);
            }

            // 2. Per-skill Insight pity stack (NOT skill leveling!)
            ch.SkillInsightStacks.TryGetValue(skillId, out var prev);
            ch.SkillInsightStacks[skillId] = prev + 1;
            result.Add(caster.Name, ColorMarkup.Wrap("dim", zh
                ? "你隱約抓到了一點訣竅，下一次施展似乎更有把握。"
                : "You feel you almost had it — your next attempt feels steadier."));

            // 3. Small chance of minor lucky side effect (tiny heal or a few gold coins)
            if (_state.Rng.NextDouble() < cfg.FailureLuckySideEffectChance)
            {
                if (_state.Rng.Next(2) == 0)
                {
                    ch.Hp = Math.Min(ch.MaxHp, ch.Hp + 3);
                    result.Add(caster.Name, ColorMarkup.Wrap("positive", zh
                        ? "散逸的微光意外撫平了你些許疲憊。"
                        : "Stray sparks unexpectedly soothe a bit of your fatigue."));
                }
                else
                {
                    ch.Gold += 2;
                    result.Add(caster.Name, ColorMarkup.Wrap("positive", zh
                        ? "你在腳邊石縫裡意外震出幾枚閃亮硬幣！"
                        : "The fizzled cast dislodges a couple of shiny coins from the flagstones!"));
                }
            }
            return false;
        }

        // =====================================================================
        // Rare Quirky Statuses ("奇葩狀態") — Never relocates, never XP/level loss!
        // =====================================================================

        public void ApplyQuirkyStatus(PlayerState player, string statusId, int? durationMs = null)
        {
            var def = _state.Content.QuirkyStatuses?.Find(statusId);
            var dur = durationMs ?? def?.DefaultDurationMs ?? 45_000;
            var now = _state.Clock.NowMs;
            var existing = player.Character.Statuses.FirstOrDefault(s => string.Equals(s.Id, statusId, StringComparison.OrdinalIgnoreCase));
            if (existing != null)
            {
                existing.ExpiresAtMs = Math.Max(existing.ExpiresAtMs, now + dur);
                return;
            }
            player.Character.Statuses.Add(new ActiveStatus
            {
                Id = statusId,
                ExpiresAtMs = now + dur
            });
        }

        public bool HasQuirkyStatus(Character ch, string statusId)
        {
            var now = _state.Clock.NowMs;
            return ch.Statuses.Any(s => string.Equals(s.Id, statusId, StringComparison.OrdinalIgnoreCase) && (s.ExpiresAtMs == 0 || s.ExpiresAtMs > now));
        }

        public Direction EffectiveMoveDirection(PlayerState player, Direction requested)
        {
            if (HasQuirkyStatus(player.Character, "reversed"))
            {
                return Directions.Opposite(requested);
            }
            return requested;
        }

        public string TransformSayForQuirky(PlayerState player, string text)
        {
            if (HasQuirkyStatus(player.Character, "chatterbox"))
            {
                var zh = Loc.IsChinese(Lang(player));
                return zh ? "咕嚕巴拉喵嗚啪嘰！" : "Blargle-fizzle-wobble-squawk!";
            }
            return text;
        }

        public string DisplayNameForViewer(PlayerState? viewer, PlayerState target)
        {
            if (viewer != null && !ReferenceEquals(viewer, target) && HasQuirkyStatus(target.Character, "hollow-name"))
            {
                return "???";
            }
            return target.Name;
        }

        public bool CanOpenChestWithQuirky(CommandResult result, PlayerState player)
        {
            if (HasQuirkyStatus(player.Character, "ghostly"))
            {
                var zh = Loc.IsChinese(Lang(player));
                result.Add(player.Name, zh ? "你目前處於幽魂化狀態，雙手直接穿過了寶箱鎖扣！" : "Your ghostly hands pass right through the chest latch!");
                result.Ok = false;
                return false;
            }
            return true;
        }
    }
}
