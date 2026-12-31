using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Game.Core
{
    public sealed partial class GameWorld
    {
        // =====================================================================
        // XP-Based Skill Training (train / practice / learn / skills)
        // NO use-based skill leveling! XP spent from current level progress only (never de-levels).
        // =====================================================================


        public string GetSkillAffinity(Character ch, string skillId)
        {
            var cls = _state.Content.Classes?.Classes.FirstOrDefault(c => string.Equals(c.Id, ch.ClassId, StringComparison.OrdinalIgnoreCase));
            var slot = cls?.LearnableSkills?.FirstOrDefault(s => string.Equals(s.SkillId, skillId, StringComparison.OrdinalIgnoreCase));
            if (slot == null) return "foreign";
            return string.IsNullOrWhiteSpace(slot.Affinity) ? "home" : slot.Affinity.ToLowerInvariant();
        }

        public double ComputeSkillSuccessChance(Character ch, string skillId)
        {
            var aff = GetSkillAffinity(ch, skillId);
            var lv = EffectiveSkillLevel(ch, skillId);
            var baseRate = aff == "home" ? 0.92 : aff == "related" ? 0.72 : 0.45;
            return Math.Min(0.99, baseRate + Math.Max(0, lv - 1) * 0.02);
        }

        public static string QualitativeAffinityLabel(string lang, string affinity)
        {
            var zh = Loc.IsChinese(lang);
            if (string.Equals(affinity, "home", StringComparison.OrdinalIgnoreCase)) return zh ? "天賦專精" : "Natural Talent";
            if (string.Equals(affinity, "related", StringComparison.OrdinalIgnoreCase)) return zh ? "習藝" : "Trained";
            return zh ? "生疏" : "Clumsy";
        }

        public int SkillXpCost(ClassSkillDef def, int nextLevel)
        {
            return Math.Max(1, def.BaseXpCost + Math.Max(0, nextLevel - 1) * def.XpCostPerLevel);
        }

        private void HandleSkillsList(CommandResult result, PlayerState player)
        {
            var lang = Lang(player);
            var zh = Loc.IsChinese(lang);
            var ch = player.Character;
            var cls = _state.Content.Classes?.Classes.FirstOrDefault(c => string.Equals(c.Id, ch.ClassId, StringComparison.OrdinalIgnoreCase));
            var catalog = _state.Content.ClassSkills ?? ClassSkillCatalog.CreateDefault();

            var sb = new StringBuilder();
            sb.AppendLine(ColorMarkup.Wrap("title", zh
                ? $"=== 技能列表（職業：{cls?.Zh ?? ch.ClassId}，可用經驗：{ch.Exp}）==="
                : $"=== Skills (Class: {cls?.En ?? ch.ClassId}, Available XP: {ch.Exp}) ==="));

            if (cls != null && cls.LearnableSkills != null && cls.LearnableSkills.Count > 0)
            {
                foreach (var slot in cls.LearnableSkills)
                {
                    var def = catalog.Find(slot.SkillId);
                    if (def == null) continue;
                    ch.SkillLevels.TryGetValue(slot.SkillId, out var curLv);
                    var name = zh ? def.Zh : def.En;
                    string desc;
                    if (def.IsMystery && !ch.RevealedMysterySkills.Contains(def.Id))
                    {
                        desc = zh ? def.DescZh : def.DescEn;
                    }
                    else if (def.IsMystery)
                    {
                        desc = zh ? def.RevealedDescZh : def.RevealedDescEn;
                    }
                    else
                    {
                        desc = zh ? def.DescZh : def.DescEn;
                    }

                    var nextLv = curLv + 1;
                    var costTag = curLv >= slot.MaxLevel
                        ? (zh ? "[已滿級]" : "[MAX]")
                        : (zh ? $"[升級需 {SkillXpCost(def, nextLv)} XP" + (curLv == 0 && def.GoldCost > 0 ? $" + {def.GoldCost}g" : "") + $"，導師：{slot.TrainerId}]"
                              : $"[Next: {SkillXpCost(def, nextLv)} XP" + (curLv == 0 && def.GoldCost > 0 ? $" + {def.GoldCost}g" : "") + $", trainer: {slot.TrainerId}]");

                    var affLabel = QualitativeAffinityLabel(lang, slot.Affinity);
                    sb.AppendLine($"- {name} ({def.Id}) Lv {curLv}/{slot.MaxLevel} [{affLabel}] {costTag}");
                    sb.AppendLine($"  {ColorMarkup.Wrap("dim", desc)}");
                }
            }
            else
            {
                sb.AppendLine(zh ? "（此職業尚未配置可學技能）" : "(No learnable skills configured for this class.)");
            }

            result.Add(player.Name, sb.ToString().TrimEnd());
        }

        private void HandleTrainSkill(CommandResult result, PlayerState player, string arg)
        {
            var lang = Lang(player);
            var zh = Loc.IsChinese(lang);
            var ch = player.Character;
            var raw = (arg ?? "").Trim();
            if (string.IsNullOrEmpty(raw))
            {
                result.Add(player.Name, zh ? "用法：train <技能名稱或ID>" : "Usage: train <skill>");
                result.Ok = false;
                return;
            }

            var cls = _state.Content.Classes?.Classes.FirstOrDefault(c => string.Equals(c.Id, ch.ClassId, StringComparison.OrdinalIgnoreCase));
            var catalog = _state.Content.ClassSkills ?? ClassSkillCatalog.CreateDefault();
            if (cls == null)
            {
                result.Ok = false;
                return;
            }

            var slot = cls.LearnableSkills.FirstOrDefault(s =>
            {
                if (string.Equals(s.SkillId, raw, StringComparison.OrdinalIgnoreCase)) return true;
                var d = catalog.Find(s.SkillId);
                return d != null && (string.Equals(d.En, raw, StringComparison.OrdinalIgnoreCase) || string.Equals(d.Zh, raw, StringComparison.OrdinalIgnoreCase));
            });

            if (slot == null)
            {
                result.Add(player.Name, zh ? $"你的職業無法學習或訓練「{raw}」。" : $"Your class cannot learn or train '{raw}'.");
                result.Ok = false;
                return;
            }

            var def = catalog.Find(slot.SkillId);
            if (def == null) { result.Ok = false; return; }

            if (ch.Level < slot.UnlockLevel)
            {
                result.Add(player.Name, zh ? $"需要等級 {slot.UnlockLevel} 才能學習此技能。" : $"Requires level {slot.UnlockLevel} to learn this skill.");
                result.Ok = false;
                return;
            }

            ch.SkillLevels.TryGetValue(slot.SkillId, out var curLv);
            if (curLv >= slot.MaxLevel)
            {
                result.Add(player.Name, zh ? $"「{def.Zh}」已達職業上限（Lv {slot.MaxLevel}）。" : $"'{def.En}' is already at your class cap (Lv {slot.MaxLevel}).");
                result.Ok = false;
                return;
            }

            var nextLv = curLv + 1;
            var xpCost = SkillXpCost(def, nextLv);
            var goldCost = curLv == 0 ? def.GoldCost : 0;

            // XP is taken ONLY from current level progress (never drops below 0, never de-levels!)
            if (ch.Exp < xpCost)
            {
                result.Add(player.Name, zh
                    ? $"當前等級累積經驗不足（需要 {xpCost} XP，目前 {ch.Exp} XP；不會降級）。"
                    : $"Not enough current-level XP (need {xpCost} XP, have {ch.Exp} XP; training never de-levels you).");
                result.Ok = false;
                return;
            }

            if (goldCost > 0 && ch.Gold < goldCost)
            {
                result.Add(player.Name, zh ? $"金幣不足（需要 {goldCost}g）。" : $"Not enough gold (need {goldCost}g).");
                result.Ok = false;
                return;
            }

            ch.Exp -= xpCost;
            ch.Gold -= goldCost;
            ch.SkillLevels[slot.SkillId] = nextLv;

            result.Add(player.Name, zh
                ? ColorMarkup.Wrap("positive", $"你消耗了 {xpCost} XP" + (goldCost > 0 ? $" 與 {goldCost}g" : "") + $"，將「{def.Zh}」提升至 Lv {nextLv}！")
                : ColorMarkup.Wrap("positive", $"You spend {xpCost} XP" + (goldCost > 0 ? $" and {goldCost}g" : "") + $" to train '{def.En}' to Lv {nextLv}!"));
        }

        // =====================================================================
        // Upgrade-Chance Skill Bonus (Blessed Hands + Steady Ritual + Fate Nudge)
        // Clamped to 5%..95%, shown in 'chance' command!
        // =====================================================================

        public double ComputeUpgradeSkillBonus(PlayerState player)
        {
            var ch = player.Character;
            var bonus = 0.0;
            // Passive Blessed Hands: +2% per level
            var bh = EffectiveSkillLevel(ch, "blessed-hands");
            if (bh > 0) bonus += bh * 0.02;
            // Passive Master Temper / Alchemic Flux: +2.5% per level
            var mt = EffectiveSkillLevel(ch, "master-temper");
            if (mt > 0) bonus += mt * 0.025;
            var af = EffectiveSkillLevel(ch, "alchemic-flux");
            if (af > 0) bonus += af * 0.025;
            // Active Steady Ritual buff: +4% + 1.5% per level
            if (player.SteadyRitualExpiresAtMs > _state.Clock.NowMs && player.SteadyRitualLevel > 0)
            {
                bonus += 0.04 + player.SteadyRitualLevel * 0.015;
            }
            return bonus;
        }

        public double ComputeFinalUpgradeChance(PlayerState player, double baseScrollChance)
        {
            var combined = baseScrollChance + ComputeUpgradeSkillBonus(player);
            return Math.Max(0.05, Math.Min(0.95, combined));
        }

        public bool TryActivateSteadyRitual(CommandResult result, PlayerState player)
        {
            var lang = Lang(player);
            var zh = Loc.IsChinese(lang);
            var lv = EffectiveSkillLevel(player.Character, "steady-ritual");
            if (lv <= 0)
            {
                result.Add(player.Name, zh ? "你尚未學會「穩定儀式」。" : "You have not learned Steady Ritual.");
                result.Ok = false;
                return true;
            }
            var now = _state.Clock.NowMs;
            if (player.SteadyRitualCooldownUntilMs > now)
            {
                result.Add(player.Name, zh ? "穩定儀式尚在冷卻中。" : "Steady Ritual is still cooling down.");
                result.Ok = false;
                return true;
            }
            player.SteadyRitualLevel = lv;
            player.SteadyRitualExpiresAtMs = now + 60_000;
            player.SteadyRitualCooldownUntilMs = now + 60_000;
            result.Add(player.Name, zh
                ? ColorMarkup.Wrap("positive", "你完成了穩定儀式，雙手穩如磐石，下一次裝備強化將更加順利！")
                : ColorMarkup.Wrap("positive", "You complete a Steady Ritual — your hands feel remarkably steady for your next upgrade!"));
            return true;
        }

        // =====================================================================
        // Permanent NPC Classes (Grandmaster+ only, with Confirm step!)
        // + De-level keeps class & unequips unmet gear
        // =====================================================================

        public NpcRankDef? GetNpcRank(string rankId)
        {
            return _state.Content.World?.NpcRanks?.FirstOrDefault(r => string.Equals(r.Id, rankId, StringComparison.OrdinalIgnoreCase));
        }

        public bool CanNpcRankGrantClass(string rankId)
        {
            var r = GetNpcRank(rankId);
            return r != null && r.CanGrantNpcClass;
        }

        private void HandleApprentice(CommandResult result, PlayerState player, string arg)
        {
            var lang = Lang(player);
            var zh = Loc.IsChinese(lang);
            var ch = player.Character;
            var raw = (arg ?? "").Trim();

            if (ch.PermanentClass)
            {
                result.Add(player.Name, zh ? "你已轉職為永久 NPC 職業，無法再次轉職。" : "Your permanent NPC class cannot be changed.");
                result.Ok = false;
                return;
            }

            if (raw.Equals("confirm", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(player.PendingApprenticeClassId))
                {
                    result.Add(player.Name, zh ? "目前沒有待確認的拜師轉職。" : "No pending apprenticeship to confirm.");
                    result.Ok = false;
                    return;
                }
                var targetCls = _state.Content.Classes?.Classes.FirstOrDefault(c =>
                    string.Equals(c.Id, player.PendingApprenticeClassId, StringComparison.OrdinalIgnoreCase));
                player.PendingApprenticeClassId = "";
                if (targetCls == null) { result.Ok = false; return; }
                if (ch.Level < targetCls.RequiredLevel)
                {
                    result.Add(player.Name, zh ? $"需要等級 {targetCls.RequiredLevel}。" : $"Requires level {targetCls.RequiredLevel}.");
                    result.Ok = false;
                    return;
                }
                if (ch.Gold < targetCls.RequiredGold)
                {
                    result.Add(player.Name, zh ? $"需要 {targetCls.RequiredGold}g 拜師費。" : $"Requires {targetCls.RequiredGold}g.");
                    result.Ok = false;
                    return;
                }
                ch.Gold -= targetCls.RequiredGold;
                ch.ClassId = targetCls.Id;
                ch.PermanentClass = true;
                result.Add(player.Name, zh
                    ? ColorMarkup.Wrap("positive", $"你正式拜入宗師門下，成為永久職業「{targetCls.Zh}」！此後將無法再更改職業。")
                    : ColorMarkup.Wrap("positive", $"You are accepted as a Grandmaster's apprentice and permanently become a {targetCls.En}!"));
                return;
            }

            var npcCls = _state.Content.Classes?.Classes.FirstOrDefault(c =>
                c.IsNpcClass && (
                    string.Equals(c.Id, raw, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(c.TrainerId, raw, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(c.En, raw, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(c.Zh, raw, StringComparison.OrdinalIgnoreCase)));
            if (npcCls == null)
            {
                result.Add(player.Name, zh ? $"找不到可拜師的宗師 NPC 職業「{raw}」。" : $"No Grandmaster NPC class found for '{raw}'.");
                result.Ok = false;
                return;
            }

            player.PendingApprenticeClassId = npcCls.Id;
            result.Add(player.Name, zh
                ? ColorMarkup.Wrap("system", $"警告：拜師成為「{npcCls.Zh}」是【永久性】決定（需要 Lv {npcCls.RequiredLevel} 與 {npcCls.RequiredGold}g），之後永遠無法再轉職！請輸入 'apprentice confirm' 確認。")
                : ColorMarkup.Wrap("system", $"WARNING: Becoming a {npcCls.En} is PERMANENT (requires Lv {npcCls.RequiredLevel}, {npcCls.RequiredGold}g) and you can never change class again! Type 'apprentice confirm' to proceed."));
        }

        /// <summary>Enforce de-level equipment rule: losing levels keeps the class, but unequips gear whose level requirement is no longer met.</summary>
        public void UnequipUnmetGear(CommandResult result, PlayerState player)
        {
            var ch = player.Character;
            var lang = Lang(player);
            var zh = Loc.IsChinese(lang);
            if (ch.Weapon != null && ch.Weapon.RequiredLevel > ch.Level)
            {
                var item = ch.Weapon;
                ch.Weapon = null;
                ch.Inventory.Add(item);
                result.Add(player.Name, zh
                    ? $"因等級不足，你的武器「{item.Name}」已自動卸下放回背包。"
                    : $"Your weapon '{item.Name}' was automatically unequipped into your inventory because you no longer meet its level requirement.");
            }
            if (ch.Armor != null && ch.Armor.RequiredLevel > ch.Level)
            {
                var item = ch.Armor;
                ch.Armor = null;
                ch.Inventory.Add(item);
                result.Add(player.Name, zh
                    ? $"因等級不足，你的護甲「{item.Name}」已自動卸下放回背包。"
                    : $"Your armor '{item.Name}' was automatically unequipped into your inventory because you no longer meet its level requirement.");
            }
        }

        // =====================================================================
        // Mystery Skills (Cryptic until triggered -> per-player reveal!)
        // =====================================================================

        public void TryRevealMysterySkill(CommandResult result, PlayerState player, string triggerKind)
        {
            var ch = player.Character;
            var catalog = _state.Content.ClassSkills;
            if (catalog == null) return;
            foreach (var def in catalog.Skills)
            {
                if (!def.IsMystery || !string.Equals(def.MysteryTrigger, triggerKind, StringComparison.OrdinalIgnoreCase)) continue;
                if (EffectiveSkillLevel(ch, def.Id) <= 0) continue;
                if (ch.RevealedMysterySkills.Contains(def.Id)) continue;
                ch.RevealedMysterySkills.Add(def.Id);
                var zh = Loc.IsChinese(Lang(player));
                result.Add(player.Name, ColorMarkup.Wrap("anomaly", zh ? def.RevealMsgZh : def.RevealMsgEn));
            }
        }

        // =====================================================================
        // Companions (Summoner / Beast Tamer / Necromancer)
        // =====================================================================

        private void HandleSummonCompanion(CommandResult result, PlayerState player, string arg)
        {
            var lang = Lang(player);
            var zh = Loc.IsChinese(lang);
            var parts = (arg ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var verb = parts.Length > 0 ? parts[0].ToLowerInvariant() : "summon";
            var skillId = verb == "tame" ? "tame-beast" : verb == "raise" ? "raise-undead" : "summon-spirit";
            var lv = EffectiveSkillLevel(player.Character, skillId);
            if (lv <= 0)
            {
                result.Add(player.Name, zh ? $"你尚未學會對應的召喚/馴服技能（{skillId}）。" : $"You have not learned the required companion skill ({skillId}).");
                result.Ok = false;
                return;
            }

            var maxComp = Math.Min(3, 1 + lv / 3);
            if (player.Companions.Count >= maxComp)
            {
                result.Add(player.Name, zh ? $"你的隨行夥伴數量已達上限（{maxComp}）。" : $"You are already at your companion limit ({maxComp}).");
                result.Ok = false;
                return;
            }

            string kind = "summon", en = "Elemental Spirit", zhName = "元素靈";
            if (verb == "tame")
            {
                if (player.Character.Area != AreaKind.Dungeon || !Map[player.Character.X, player.Character.Y].HasMonsters)
                {
                    result.Add(player.Name, zh ? "這裡沒有可馴服的野生怪物。" : "There is no wild monster here to tame.");
                    result.Ok = false;
                    return;
                }
                var mon = Map[player.Character.X, player.Character.Y].Monsters[0];
                Map[player.Character.X, player.Character.Y].Monsters.RemoveAt(0);
                kind = "pet";
                en = mon.Name;
                zhName = string.IsNullOrWhiteSpace(mon.ZhName) ? mon.Name : mon.ZhName;
            }
            else if (verb == "raise")
            {
                if (player.Character.Area != AreaKind.Dungeon || Map[player.Character.X, player.Character.Y].Corpses.Count == 0)
                {
                    result.Add(player.Name, zh ? "地上沒有可喚醒的屍骸。" : "There is no corpse on this tile to raise.");
                    result.Ok = false;
                    return;
                }
                Map[player.Character.X, player.Character.Y].Corpses.RemoveAt(0);
                kind = "undead";
                en = "Risen Skeleton";
                zhName = "喚醒骷髏";
            }

            var comp = new CompanionInstance
            {
                Id = "comp-" + Guid.NewGuid().ToString("N").Substring(0, 6),
                OwnerName = player.Name,
                Kind = kind,
                En = en,
                Zh = zhName,
                Hp = 20 + lv * 8,
                MaxHp = 20 + lv * 8,
                Atk = 4 + lv * 2,
                Area = player.Character.Area,
                X = player.Character.X,
                Y = player.Character.Y,
                ExpiresAtMs = _state.Clock.NowMs + 180_000
            };
            player.Companions.Add(comp);

            var tag = FormatCompanionTag(lang, comp);
            result.Add(player.Name, zh ? ColorMarkup.Wrap("positive", $"{tag} 來到你身邊並開始跟隨你！") : ColorMarkup.Wrap("positive", $"{tag} joins your side and follows you!"));
        }

        public static string FormatCompanionTag(string lang, CompanionInstance c)
        {
            var zh = Loc.IsChinese(lang);
            var kindZh = c.Kind == "pet" ? "戰寵" : c.Kind == "undead" ? "亡靈" : "召喚物";
            return zh ? $"{c.Zh} ({c.OwnerName}的{kindZh})" : $"{c.En} ({c.OwnerName}'s {c.Kind})";
        }

        private void SyncCompanionsWithOwner(PlayerState owner)
        {
            var now = _state.Clock.NowMs;
            owner.Companions.RemoveAll(c => c.Hp <= 0 || (c.ExpiresAtMs > 0 && c.ExpiresAtMs <= now));
            foreach (var c in owner.Companions)
            {
                c.Area = owner.Character.Area;
                c.X = owner.Character.X;
                c.Y = owner.Character.Y;
            }
        }

        private void DesummonAllCompanions(PlayerState owner)
        {
            owner.Companions.Clear();
        }

        // =====================================================================
        // Deterministic Seeded Nation/Region NPC & Trainer Distributor
        // =====================================================================

        public List<DistributedNpcPlacement> DistributeNpcPlacements(int seed)
        {
            var rng = new Random(seed);
            var nations = (_state.Content.World?.Nations?.Select(n => n.Id).ToList()) ?? new List<string> { "valen", "kaldor", "sable-coast" };
            if (nations.Count == 0) nations = new List<string> { "valen", "kaldor", "sable-coast" };
            var npcClasses = (_state.Content.Classes?.Classes.Where(c => c.IsNpcClass).ToList()) ?? new List<ClassDef>();
            var ranks = (_state.Content.World?.NpcRanks?.Select(r => r.Id).ToList()) ?? new List<string> { "apprentice", "skilled", "veteran", "expert", "master", "grandmaster", "legend" };

            var list = new List<DistributedNpcPlacement>();
            // Guarantee every NPC class has a Grandmaster/Legend mentor across nations, and every rank tier exists in every nation
            foreach (var nation in nations)
            {
                foreach (var rank in ranks)
                {
                    var rx = 1 + rng.Next(Math.Max(1, Town.Width - 2));
                    var ry = 1 + rng.Next(Math.Max(1, Town.Height - 2));
                    list.Add(new DistributedNpcPlacement
                    {
                        NpcId = $"{nation}-{rank}-trainer",
                        Profession = "class-trainer",
                        RankId = rank,
                        NationId = nation,
                        RegionId = $"{nation}-region-{1 + rng.Next(3)}",
                        X = rx,
                        Y = ry
                    });
                }
            }
            for (var i = 0; i < npcClasses.Count; i++)
            {
                var nc = npcClasses[i];
                var nation = nations[i % nations.Count];
                list.Add(new DistributedNpcPlacement
                {
                    NpcId = nc.TrainerId,
                    Profession = nc.Id,
                    RankId = "grandmaster",
                    GrantsClassId = nc.Id,
                    NationId = nation,
                    RegionId = $"{nation}-secret-{1 + rng.Next(4)}",
                    X = 1 + rng.Next(Math.Max(1, Map.Width - 2)),
                    Y = 1 + rng.Next(Math.Max(1, Map.Height - 2))
                });
            }
            return list;
        }

        private void HandleDumpPlacements(CommandResult result, PlayerState player, string arg)
        {
            var seed = int.TryParse((arg ?? "").Trim(), out var s) ? s : 1337;
            var placements = DistributeNpcPlacements(seed);
            var lines = placements.Select(p => $"{p.NationId}/{p.RegionId}: {p.NpcId} [{p.RankId}] class={p.GrantsClassId} ({p.X},{p.Y})");
            result.Add(player.Name, $"[Admin Placements seed={seed}, count={placements.Count}]\n" + string.Join("\n", lines));
        }
    }
}
