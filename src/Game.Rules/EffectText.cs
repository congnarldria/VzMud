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
            if (string.Equals(item.ShortId, "sword", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(item.Name, Loc.T("en", "item.starter"), StringComparison.Ordinal))
            {
                baseName = Loc.T("zh-TW", "item.starter");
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
                var name = defn == null ? status.Id : (Loc.IsChinese(lang) ? defn.Zh : defn.En);
                var colour = defn != null && defn.Negative ? "negative" : "positive";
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
                var defn = EffectCatalog.Enchantments.FindStatus(status.Id);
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
                    line += Loc.IsChinese(lang) ? " 剩餘 " + remain + " 秒" : " " + remain + "s left";
                }

                sb.AppendLine(line);
            }
        }
    }
}
