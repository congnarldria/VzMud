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
                    result.Messages[result.Messages.Count - 1].MarkFilterable(caster.Name);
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
                result.Messages[result.Messages.Count - 1].MarkFilterable(caster.Name);
                if (!string.IsNullOrWhiteSpace(targetName) && Find(targetName) != null)
                    result.Add(targetName, RenderFlavourLine(flavour, "target", false, lang, casterLabel, targetLabel), MessageScope.Self);
            }

            if (isEvil || isMighty)
            {
                // Backlash penalty (never relocates, never causes XP/level loss outside normal death!)
                var selfDmg = Math.Max(1, (int)Math.Round(ch.MaxHp * cfg.BacklashSelfDamageFraction * (isMighty ? 1.4 : 1.0)));
                var manaBurn = Math.Max(1, (int)Math.Round(ch.MaxMana * cfg.BacklashManaBurnFraction));
                ch.Hp = Math.Max(1, ch.Hp - selfDmg);
                AfterPlayerDamage(result, caster, selfDmg, caster: caster.Name);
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

        // =====================================================================
        // Anomaly Item Quirky Status Properties (Triggered Passive + Active Invoke)
        // =====================================================================

        public static ItemQuirkyProperty? RollAnomalyQuirkyProperty(Random rng, QuirkyStatusCatalog? catalog)
        {
            if (catalog == null || catalog.Statuses.Count == 0) return null;
            var picked = catalog.Statuses[rng.Next(catalog.Statuses.Count)];
            var activeMode = rng.Next(2) == 0;
            var isEvilOrMighty = string.Equals(picked.Id, "cursed-luck", StringComparison.OrdinalIgnoreCase) ||
                                 string.Equals(picked.Id, "glass-body", StringComparison.OrdinalIgnoreCase) ||
                                 string.Equals(picked.Id, "rift-touched", StringComparison.OrdinalIgnoreCase);

            if (activeMode)
            {
                return new ItemQuirkyProperty
                {
                    StatusId = picked.Id,
                    Mode = "active",
                    Trigger = "",
                    TargetSelf = true,
                    CooldownMs = 30_000,
                    IsEvilOrMighty = isEvilOrMighty
                };
            }

            var triggerId = catalog.Triggers.Count > 0
                ? catalog.Triggers[rng.Next(catalog.Triggers.Count)].Id
                : "on-crit";
            return new ItemQuirkyProperty
            {
                StatusId = picked.Id,
                Mode = "triggered",
                Trigger = triggerId,
                TargetSelf = true,
                CooldownMs = 0,
                IsEvilOrMighty = isEvilOrMighty
            };
        }

        public bool TriggerEquippedQuirkyPassives(CommandResult result, PlayerState player, string triggerCondition, DateTimeOffset? utcNow = null)
        {
            if (string.Equals(triggerCondition, "at-night", StringComparison.OrdinalIgnoreCase) &&
                !IsPlayerAtNight(player.Character, utcNow))
            {
                return false;
            }

            var triggered = false;
            var zh = Loc.IsChinese(Lang(player));
            var items = new[] { player.Character.Weapon, player.Character.Armor };
            foreach (var item in items)
            {
                var prop = item?.QuirkyProperty;
                if (prop == null || !string.Equals(prop.Mode, "triggered", StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.Equals(prop.Trigger, triggerCondition, StringComparison.OrdinalIgnoreCase)) continue;

                ApplyQuirkyStatus(player, prop.StatusId);
                var def = _state.Content.QuirkyStatuses?.Find(prop.StatusId);
                var sName = def != null ? (zh ? def.Zh : def.En) : prop.StatusId;
                result.Add(player.Name, ColorMarkup.Wrap("quirky", zh
                    ? $"{item!.Name} 上的奇葩特質甦醒了：[{sName}]！"
                    : $"The quirky essence of {item!.Name} stirs: [{sName}]!"));
                triggered = true;
            }
            return triggered;
        }

        public bool HandleInvokeItem(CommandResult result, PlayerState player, string argument, bool? forceSuccess = null)
        {
            var zh = Loc.IsChinese(Lang(player));
            var tokens = (argument ?? "").Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 0)
            {
                result.Add(player.Name, zh ? "用法：invoke <物品名稱> [目標]" : "Usage: invoke <item> [target]");
                result.Ok = false;
                return false;
            }

            var itemName = tokens[0];
            var targetName = tokens.Length > 1 ? tokens[1] : "";
            var item = FindOwned(player, itemName);
            if (item == null || item.QuirkyProperty == null || !string.Equals(item.QuirkyProperty.Mode, "active", StringComparison.OrdinalIgnoreCase))
            {
                result.Add(player.Name, zh ? "這件物品沒有可主動喚起的奇葩狀態。" : "That item has no active quirky status to invoke.");
                result.Ok = false;
                return false;
            }

            var prop = item.QuirkyProperty;
            var now = _state.Clock.NowMs;
            if (prop.LastUsedAtMs >= 0 && now - prop.LastUsedAtMs < prop.CooldownMs)
            {
                result.Add(player.Name, zh ? "這件物品的奇葩氣息尚未平復，暫時無法再次喚起。" : "The item's quirky resonance has not yet settled.");
                result.Ok = false;
                return false;
            }

            prop.LastUsedAtMs = now;
            var tags = prop.IsEvilOrMighty ? new List<string> { "evil" } : new List<string>();
            var succeeded = ResolveSkillCastOutcome(result, player, "invoke:" + prop.StatusId, manaCost: 6, tags: tags, flavour: null, targetName: targetName, forceSuccess: forceSuccess);
            if (!succeeded) return false;

            var targetPlayer = (!string.IsNullOrWhiteSpace(targetName) ? Find(targetName) : null) ?? player;
            ApplyQuirkyStatus(targetPlayer, prop.StatusId);
            var def = _state.Content.QuirkyStatuses?.Find(prop.StatusId);
            var sName = def != null ? (zh ? def.Zh : def.En) : prop.StatusId;
            result.Add(player.Name, ColorMarkup.Wrap("quirky", zh
                ? $"你喚起了 {item.Name} 的奇葩之力，[{sName}] 降臨在 {targetPlayer.Name} 身上！"
                : $"You invoke {item.Name}, wrapping {targetPlayer.Name} in [{sName}]!"));
            return true;
        }

        // =====================================================================
        // Per-Player Real-Time Timezone & Real-Time Usable Windows
        // =====================================================================

        public static TimeZoneInfo ResolvePlayerTimeZone(Character ch)
        {
            var id = string.IsNullOrWhiteSpace(ch?.TimeZoneId) ? "Asia/Taipei" : ch!.TimeZoneId.Trim();
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch
            {
                try { return TimeZoneInfo.FindSystemTimeZoneById("Asia/Taipei"); }
                catch { return TimeZoneInfo.Utc; }
            }
        }

        public static DateTimeOffset GetPlayerLocalTime(Character ch, DateTimeOffset? utcNow = null)
        {
            var now = utcNow ?? DateTimeOffset.UtcNow;
            var tz = ResolvePlayerTimeZone(ch);
            return TimeZoneInfo.ConvertTime(now, tz);
        }

        public static string GetPlayerTimeOfDay(Character ch, DateTimeOffset? utcNow = null)
        {
            var hour = GetPlayerLocalTime(ch, utcNow).Hour;
            if (hour >= 5 && hour < 8) return "dawn";
            if (hour >= 8 && hour < 17) return "day";
            if (hour >= 17 && hour < 20) return "dusk";
            return "night";
        }

        public static bool IsPlayerAtNight(Character ch, DateTimeOffset? utcNow = null)
            => string.Equals(GetPlayerTimeOfDay(ch, utcNow), "night", StringComparison.OrdinalIgnoreCase);

        public static bool IsSkillAllowedInTimeWindow(Character ch, IList<string>? allowedWindows, DateTimeOffset? utcNow = null)
        {
            if (allowedWindows == null || allowedWindows.Count == 0) return true;
            var tod = GetPlayerTimeOfDay(ch, utcNow);
            return allowedWindows.Any(w => string.Equals(w, tod, StringComparison.OrdinalIgnoreCase));
        }

        public static bool TrySetPlayerTimeZone(Character ch, string tzId)
        {
            if (string.IsNullOrWhiteSpace(tzId)) return false;
            try
            {
                var tz = TimeZoneInfo.FindSystemTimeZoneById(tzId.Trim());
                ch.TimeZoneId = tz.Id;
                return true;
            }
            catch
            {
                return false;
            }
        }

        public bool SetPlayerTimeZone(string playerName, string tzId)
        {
            lock (_state.Sync)
            {
                var p = Find(playerName);
                if (p == null) return false;
                return TrySetPlayerTimeZone(p.Character, tzId);
            }
        }

        public void HandleTimezoneCommand(CommandResult result, PlayerState player, string argument)
        {
            var zh = Loc.IsChinese(Lang(player));
            var arg = (argument ?? "").Trim();
            if (string.IsNullOrEmpty(arg))
            {
                var local = GetPlayerLocalTime(player.Character);
                var tod = GetPlayerTimeOfDay(player.Character);
                result.Add(player.Name, zh
                    ? $"目前時區：{player.Character.TimeZoneId}（當地時間 {local:HH:mm}，時段：{tod}）"
                    : $"Current timezone: {player.Character.TimeZoneId} (local time {local:HH:mm}, window: {tod})");
                return;
            }

            if (!TrySetPlayerTimeZone(player.Character, arg))
            {
                result.Add(player.Name, zh
                    ? $"無法辨識的 IANA 時區：{arg}（範例：Asia/Taipei、America/New_York、UTC）。"
                    : $"Unknown IANA timezone: {arg} (examples: Asia/Taipei, America/New_York, UTC).");
                result.Ok = false;
                return;
            }

            var updated = GetPlayerLocalTime(player.Character);
            result.Add(player.Name, zh
                ? $"已將你的時區更新為 {player.Character.TimeZoneId}（當地時間 {updated:HH:mm}）。"
                : $"Timezone updated to {player.Character.TimeZoneId} (local time {updated:HH:mm}).");
        }

    }
}
