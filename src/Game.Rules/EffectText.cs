using System.Linq;
using System;
using System.Collections.Generic;
using System.Text;

namespace Game.Core
{
    /// <summary>Builds modified names and coloured enchantment or status tags.</summary>
    public static class EffectText
    {
        public static string EnglishCreatureName(MonsterSpawn spawn)
        {
            var baseName = string.IsNullOrWhiteSpace(spawn.Name) ? Loc.MonsterName("en", spawn.TemplateId) : spawn.Name;
            return PrefixModifiers(spawn.Modifiers, baseName, "en") ;
        }

        public static string ChineseCreatureName(MonsterSpawn spawn)
        {
            var baseName = !string.IsNullOrWhiteSpace(spawn.ZhName) ? spawn.ZhName : Loc.MonsterName("zh-TW", spawn.TemplateId);
            if (string.IsNullOrWhiteSpace(baseName) || baseName == "monster." + spawn.TemplateId)
            {
                baseName = string.IsNullOrWhiteSpace(spawn.Name) ? spawn.TemplateId : spawn.Name;
            }

            return PrefixModifiers(spawn.Modifiers, baseName, "zh-TW");
        }

        public static string EnglishItemName(Item item)
        {
            var name = PrefixQuality(item, PrefixModifiers(item.Modifiers, item.Name, "en"), "en");
            if (item.UpgradeLevel > 0)
            {
                name += " +" + item.UpgradeLevel;
            }

            return name + MarkerSuffix(item, "en");
        }

        public static string ChineseItemName(Item item)
        {
            var baseName = !string.IsNullOrWhiteSpace(item.ZhName) ? item.ZhName : item.Name;
            if (string.IsNullOrWhiteSpace(item.ZhName))
            {
                var translated = "";
                if (item.Name == Loc.T("en", "item.potion")) translated = Loc.T("zh-TW", "item.potion");
                else if (item.Name == Loc.T("en", "item.potionStrong")) translated = Loc.T("zh-TW", "item.potionStrong");
                else if (item.Name == "Potion") translated = "藥水";
                else if (item.Name == Loc.T("en", "item.starter")) translated = Loc.T("zh-TW", "item.starter");
                if (translated.Length == 0)
                {
                    var template = EffectCatalog.Items.FirstOrDefault(t =>
                        string.Equals(t.Id, item.ShortId, StringComparison.OrdinalIgnoreCase) &&
                        !string.IsNullOrWhiteSpace(t.Zh) &&
                        (string.Equals(t.Name, item.Name, StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(item.Name)));
                    if (template == null)
                        template = EffectCatalog.Items.FirstOrDefault(t => string.Equals(t.Name, item.Name, StringComparison.OrdinalIgnoreCase));
                    if (template != null) translated = template.Zh ?? "";
                }
                if (translated.Length == 0)
                {
                    var food = EffectCatalog.Foods?.Find(item.ShortId ?? "");
                    if (food != null) translated = food.Zh;
                }
                if (translated.Length > 0) baseName = translated;
            }

            var name = PrefixQuality(item, PrefixModifiers(item.Modifiers, baseName, "zh-TW"), "zh-TW");
            if (item.UpgradeLevel > 0)
            {
                name += " +" + item.UpgradeLevel;
            }

            return name + MarkerSuffix(item, "zh-TW");
        }

        public static string MarkerSuffix(Item item, string lang)
        {
            var sb = new StringBuilder();
            var rules = EffectCatalog.Upgrades;
            if (item.Anomaly)
            {
                var word = Loc.IsChinese(lang) ? rules.AnomalyZh : rules.AnomalyEn;
                sb.Append(' ').Append(ColorMarkup.Wrap("anomaly", "[" + word + "]"));
            }

            return sb.ToString();
        }

        public static string SocketMark(Item item)
        {
            if (item == null || item.SocketCount <= 0)
            {
                return "";
            }

            var filled = 0;
            if (item.Sockets != null)
            {
                for (var i = 0; i < item.Sockets.Count; i++)
                {
                    if (!string.IsNullOrWhiteSpace(item.Sockets[i]))
                    {
                        filled++;
                    }
                }
            }

            return " <" + filled + "/" + item.SocketCount + ">";
        }

        public static string SocketLine(Item item, string lang)
        {
            if (item == null || item.SocketCount <= 0)
            {
                return "";
            }

            var parts = new List<string>();
            for (var i = 0; i < item.SocketCount; i++)
            {
                var socket = item.Sockets != null && i < item.Sockets.Count ? item.Sockets[i] : "";
                string gemId;
                string tierId;
                if (!EffectRuntime.SplitSocket(socket, out gemId, out tierId))
                {
                    parts.Add("[" + Loc.T(lang, "socket.empty") + "]");
                    continue;
                }

                var gem = EffectCatalog.Gems.FindGem(gemId);
                var tier = EffectCatalog.Gems.FindTier(tierId);
                var gemName = gem == null ? gemId : (Loc.IsChinese(lang) ? gem.Zh : gem.Name);
                if (tier != null && !string.IsNullOrWhiteSpace(Loc.IsChinese(lang) ? tier.Zh : tier.Name))
                {
                    gemName = (Loc.IsChinese(lang) ? tier.Zh : tier.Name) + (Loc.IsChinese(lang) ? "" : " ") + gemName;
                }

                parts.Add("[" + gemName + "]");
            }

            return Loc.T(lang, "socket.line") + " " + string.Join(" ", parts);
        }

        private static void AppendSkillLines(StringBuilder sb, Item item, string lang)
        {
            if (item.Skills == null)
            {
                return;
            }

            foreach (var id in item.Skills)
            {
                var skill = EffectCatalog.Skills.Find(id);
                if (skill == null)
                {
                    continue;
                }

                var name = Loc.IsChinese(lang) ? skill.Zh : skill.En;
                var desc = Loc.IsChinese(lang) ? skill.DescriptionZh : skill.DescriptionEn;
                var rarity = EffectCatalog.Skills.FindRarity(skill.Rarity);
                var rarityName = rarity == null ? skill.Rarity : (Loc.IsChinese(lang) ? rarity.Zh : rarity.En);
                sb.AppendLine(ColorMarkup.Wrap("anomalySkill", "[" + Loc.T(lang, "skill.anomaly") + "]") + " " +
                              ColorMarkup.Wrap("anomaly", name) + " " + ColorMarkup.Wrap("rarity", rarityName) + " " + desc);
            }
        }

        private static string PrefixQuality(Item item, string name, string lang)
        {
            var grade = EffectCatalog.Quality.Find(item.QualityId);
            if (grade == null)
            {
                return name;
            }

            if (Loc.IsChinese(lang))
            {
                var word = string.IsNullOrWhiteSpace(grade.Zh) ? grade.En : grade.Zh;
                return word + "的" + name;
            }

            return grade.En + " " + name;
        }

        public static string EnglishChestName(Chest chest)
        {
            var baseName = string.IsNullOrWhiteSpace(chest.Name) ? Loc.T("en", "chest.name") : chest.Name;
            return PrefixModifiers(chest.Modifiers, baseName, "en");
        }

        public static string ChineseChestName(Chest chest)
        {
            var baseName = string.IsNullOrWhiteSpace(chest.Name) ? Loc.T("zh-TW", "chest.name") : chest.Name;
            return PrefixModifiers(chest.Modifiers, baseName, "zh-TW");
        }

        public static string TagsForItem(Item item, string lang)
        {
            return EnchantmentTags(item.Enchantments, lang);
        }

        public static string TagsForCreatureStatuses(List<ActiveStatus>? statuses, string lang)
        {
            if (statuses == null || statuses.Count == 0) return "";
            return TagsForStatuses(statuses.Where(s => s != null && (!EffectRuntime.IsFoodStatus(s) || EffectRuntime.IsEarnedNpcFood(s))).ToList(), lang);
        }

        public static string TagsForStatuses(List<ActiveStatus>? statuses, string lang)
        {
            if (statuses == null || statuses.Count == 0)
            {
                return "";
            }

            var nonFood = new List<ActiveStatus>();
            var food = new List<ActiveStatus>();
            foreach (var status in statuses)
            {
                if (status != null && status.Id != null && status.Id.StartsWith("food:", StringComparison.OrdinalIgnoreCase))
                {
                    food.Add(status);
                }
                else if (status != null)
                {
                    nonFood.Add(status);
                }
            }

            var sb = new StringBuilder();
            sb.Append(' ');
            foreach (var status in nonFood)
            {
                var defn = EffectCatalog.Enchantments.FindStatus(status.Id);
                var allergic = status.Id == "allergic" && defn == null;
                var name = allergic ? (Loc.IsChinese(lang) ? "過敏" : "Allergic") : defn == null ? status.Id : (Loc.IsChinese(lang) ? defn.Zh : defn.En);
                var colour = allergic || (defn != null && defn.Negative) ? "negative" : "positive";
                sb.Append(ColorMarkup.Wrap(colour, "(" + name + ")"));
            }

            foreach (var status in food)
            {
                var f = EffectCatalog.Foods.Find(status.Id);
                var name = f == null ? status.Id.Substring(5) : (Loc.IsChinese(lang) ? f.Zh : f.En);
                sb.Append(ColorMarkup.Wrap("positive", "(" + name + ")"));
            }

            return sb.ToString();
        }

        public static string DescribeEffects(Item item, string lang)
        {
            return DescribeEffects(item, lang, null);
        }

        public static string DescribeEffects(Item item, string lang, Character? viewer)
        {
            var sb = new StringBuilder();
            AppendModifierLines(sb, item.Modifiers, lang);
            if (item.Enchantments != null)
            {
                foreach (var applied in item.Enchantments)
                {
                    var defn = EffectCatalog.Enchantments.FindEnchantment(applied.Id);
                    if (defn == null)
                    {
                        continue;
                    }

                    var name = Loc.IsChinese(lang) ? defn.Zh : defn.En;
                    var desc = Loc.IsChinese(lang) ? defn.DescriptionZh : defn.DescriptionEn;
                    var colour = defn.Negative ? "negative" : "positive";
                    sb.AppendLine(ColorMarkup.Wrap(colour, "[" + name + "]") + " " + desc);
                }
            }

            if (item.Anomaly)
            {
                AppendSkillLines(sb, item, lang);
            }

            if (item.QuirkyProperty != null)
            {
                var qLine = FormatItemQuirkyLine(item.QuirkyProperty, EffectCatalog.QuirkyStatuses, lang);
                if (!string.IsNullOrWhiteSpace(qLine)) sb.AppendLine(qLine);
            }

            var classLine = CharacterStats.ClassRestrictionLine(viewer, item, lang);
            if (!string.IsNullOrWhiteSpace(classLine))
            {
                sb.AppendLine(classLine);
            }

            var affinity = CharacterStats.AffinityLine(viewer, item, lang);
            if (!string.IsNullOrWhiteSpace(affinity))
            {
                sb.AppendLine(affinity);
            }

            var req = CharacterStats.RequirementLine(viewer, item, lang);
            if (!string.IsNullOrWhiteSpace(req))
            {
                sb.AppendLine(req);
            }

            var sockets = SocketLine(item, lang);
            if (!string.IsNullOrWhiteSpace(sockets))
            {
                sb.AppendLine(sockets);
            }

            return sb.ToString().TrimEnd();
        }

        public static string DescribeEffectsForChest(Chest chest, string lang)
        {
            var sb = new StringBuilder();
            AppendModifierLines(sb, chest.Modifiers, lang);
            return sb.ToString().TrimEnd();
        }

        public static string DescribeCreature(MonsterSpawn spawn, string lang, long now)
        {
            var sb = new StringBuilder();
            AppendModifierLines(sb, spawn.Modifiers, lang);
            AppendStatusLines(sb, spawn.Statuses, lang, now);
            return sb.ToString().TrimEnd();
        }

        public static string FormatRemainingTimeQualitative(long remainingMs, string lang)
        {
            var zh = Loc.IsChinese(lang);
            if (remainingMs <= 0) return zh ? "即將消散" : "fading";
            if (remainingMs < 10_000) return zh ? "即將消散" : "fading";
            if (remainingMs < 30_000) return zh ? "漸弱" : "waning";
            if (remainingMs < 90_000) return zh ? "持續中" : "lingering";
            return zh ? "穩固" : "steady";
        }

        public static int StatusDisplayBucket(ActiveStatus status, QuirkyStatusCatalog? quirkyCatalog)
        {
            if (status == null || string.IsNullOrWhiteSpace(status.Id)) return 0;
            if (status.Id.StartsWith("food-", StringComparison.OrdinalIgnoreCase) ||
                status.Id.StartsWith("ate-", StringComparison.OrdinalIgnoreCase) ||
                status.Id.Contains("food", StringComparison.OrdinalIgnoreCase))
                return 2; // Food ALWAYS last of all!
            if (quirkyCatalog != null && quirkyCatalog.Find(status.Id) != null)
                return 1; // Quirky AFTER all normal positive/negative effects, BEFORE food!
            return 0; // Normal positive/negative effects first
        }

        public static List<ActiveStatus> OrderStatusesForDisplay(IEnumerable<ActiveStatus>? statuses, QuirkyStatusCatalog? quirkyCatalog, long now)
        {
            if (statuses == null) return new List<ActiveStatus>();
            return statuses
                .Where(s => s != null && (s.ExpiresAtMs == 0 || s.ExpiresAtMs > now))
                .OrderBy(s => StatusDisplayBucket(s, quirkyCatalog))
                .ToList();
        }

        public static string FormatOrderedStatusTags(IEnumerable<ActiveStatus>? statuses, QuirkyStatusCatalog? quirkyCatalog, string lang, long now)
        {
            var ordered = OrderStatusesForDisplay(statuses, quirkyCatalog, now);
            if (ordered.Count == 0) return "";
            var zh = Loc.IsChinese(lang);
            var parts = new List<string>();
            foreach (var s in ordered)
            {
                var bucket = StatusDisplayBucket(s, quirkyCatalog);
                var remText = s.ExpiresAtMs > 0 ? " — " + FormatRemainingTimeQualitative(s.ExpiresAtMs - now, lang) : "";
                if (bucket == 1)
                {
                    var q = quirkyCatalog?.Find(s.Id);
                    var label = q != null ? (zh ? q.Zh : q.En) : s.Id;
                    parts.Add(ColorMarkup.Wrap("quirky", "[" + label + remText + "]"));
                }
                else if (bucket == 2)
                {
                    parts.Add(ColorMarkup.Wrap("positive", "[" + s.Id + remText + "]"));
                }
                else
                {
                    var defn = EffectCatalog.Enchantments.FindStatus(s.Id);
                    var label = defn != null ? (zh ? defn.Zh : defn.En) : s.Id;
                    var col = defn != null && defn.Negative ? "negative" : "positive";
                    parts.Add(ColorMarkup.Wrap(col, "[" + label + remText + "]"));
                }
            }
            return string.Join(" ", parts);
        }

        public static string FormatItemQuirkyLine(ItemQuirkyProperty prop, QuirkyStatusCatalog? catalog, string lang)
        {
            var zh = Loc.IsChinese(lang);
            var def = catalog?.Find(prop.StatusId);
            var statusName = def != null ? (zh ? def.Zh : def.En) : prop.StatusId;
            var colorKey = "quirky";
            var badge = ColorMarkup.Wrap(colorKey, "[" + (zh ? "奇葩狀態: " : "Quirky: ") + statusName + "]");
            if (string.Equals(prop.Mode, "active", StringComparison.OrdinalIgnoreCase))
            {
                return badge + " " + (zh ? "可主動喚起（invoke）。" : "can be invoked on command.");
            }
            var trig = catalog?.FindTrigger(prop.Trigger);
            var hint = trig != null ? (zh ? trig.HintZh : trig.HintEn) : (zh ? "會在特定契機下浮現" : "stirs under unusual conditions");
            return badge + " " + hint + (zh ? "。" : ".");
        }

        public static string DescribeStatuses(List<ActiveStatus>? statuses, string lang, long now)
        {
            var sb = new StringBuilder();
            AppendStatusLines(sb, statuses, lang, now);
            return sb.ToString().TrimEnd();
        }

        public static IEnumerable<string> VisibleWords(List<AppliedModifier>? modifiers)
        {
            if (modifiers == null)
            {
                yield break;
            }

            foreach (var applied in modifiers)
            {
                if (!applied.Revealed)
                {
                    continue;
                }

                var defn = EffectCatalog.Modifiers.Find(applied.Id);
                if (defn == null)
                {
                    continue;
                }

                yield return defn.En;
                foreach (var word in defn.En.Split(new[] { ' ', '-' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    yield return word;
                }
            }
        }

        public static IEnumerable<string> EnchantmentWords(List<AppliedEnchantment>? list)
        {
            if (list == null)
            {
                yield break;
            }

            foreach (var applied in list)
            {
                var defn = EffectCatalog.Enchantments.FindEnchantment(applied.Id);
                if (defn != null)
                {
                    yield return defn.En;
                    yield return defn.Id;
                }
            }
        }

        private static string PrefixModifiers(List<AppliedModifier>? modifiers, string baseName, string lang)
        {
            if (modifiers == null || modifiers.Count == 0)
            {
                return baseName;
            }

            var parts = new List<string>();
            foreach (var applied in modifiers)
            {
                if (!applied.Revealed)
                {
                    continue;
                }

                var defn = EffectCatalog.Modifiers.Find(applied.Id);
                if (defn == null)
                {
                    continue;
                }

                parts.Add(Loc.IsChinese(lang) ? (string.IsNullOrWhiteSpace(defn.Zh) ? defn.En : defn.Zh) : defn.En);
            }

            if (parts.Count == 0)
            {
                return baseName;
            }

            return string.Join(Loc.IsChinese(lang) ? "" : " ", parts) + (Loc.IsChinese(lang) ? "" : " ") + baseName;
        }

        private static string EnchantmentTags(List<AppliedEnchantment>? list, string lang)
        {
            if (list == null || list.Count == 0)
            {
                return "";
            }

            var sb = new StringBuilder();
            foreach (var applied in list)
            {
                var defn = EffectCatalog.Enchantments.FindEnchantment(applied.Id);
                var name = defn == null ? applied.Id : (Loc.IsChinese(lang) ? defn.Zh : defn.En);
                var colour = defn != null && defn.Negative ? "negative" : "positive";
                sb.Append(' ').Append(ColorMarkup.Wrap(colour, "[" + name + "]"));
            }

            return sb.ToString();
        }

        private static void AppendModifierLines(StringBuilder sb, List<AppliedModifier>? modifiers, string lang)
        {
            if (modifiers == null)
            {
                return;
            }

            foreach (var applied in modifiers)
            {
                if (!applied.Revealed)
                {
                    continue;
                }

                var defn = EffectCatalog.Modifiers.Find(applied.Id);
                if (defn == null)
                {
                    continue;
                }

                var name = Loc.IsChinese(lang) ? defn.Zh : defn.En;
                sb.AppendLine(name);
            }
        }

        private static void AppendStatusLines(StringBuilder sb, List<ActiveStatus>? statuses, string lang, long now)
        {
            if (statuses == null)
            {
                return;
            }

            foreach (var status in statuses)
            {
                if (status == null) continue;
                if (EffectRuntime.IsFoodStatus(status) && !status.EarnedFromFeeding) continue;
                if (status.EarnedFromFeeding && EffectRuntime.IsFoodStatus(status)) continue; // Described separately by the NPC feeding view.
                var defn = EffectCatalog.Enchantments.FindStatus(status.Id);
                if (defn == null && status.Id == "allergic")
                    defn = new StatusDef { Id = "allergic", En = "Allergic", Zh = "過敏", DescriptionEn = "Sneezing and itching after an unlucky snack.", DescriptionZh = "吃了不合體質的食物，又打噴嚏又發癢。", Negative = true };
                if (defn == null)
                {
                    continue;
                }

                var name = Loc.IsChinese(lang) ? defn.Zh : defn.En;
                var desc = Loc.IsChinese(lang) ? defn.DescriptionZh : defn.DescriptionEn;
                var colour = defn.Negative ? "negative" : "positive";
                var line = ColorMarkup.Wrap(colour, "[" + name + "]") + " " + desc;
                if (status.ExpiresAtMs > 0)
                {
                    var remain = Math.Max(0, (status.ExpiresAtMs - now + 999) / 1000);
                    if (status.EarnedFromFeeding)
                        line += Loc.IsChinese(lang) ? "（" + FormatRemainingTimeQualitative(status.ExpiresAtMs - now, lang) + "）"
                                                   : " (" + FormatRemainingTimeQualitative(status.ExpiresAtMs - now, lang) + ")";
                    else
                        line += Loc.IsChinese(lang) ? " 剩餘 " + remain + " 秒" : " " + remain + "s left";
                }

                sb.AppendLine(line);
            }
        }
    }
}
