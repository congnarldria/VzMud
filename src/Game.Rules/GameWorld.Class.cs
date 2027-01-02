using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Game.Core
{
    public sealed partial class GameWorld
    {
        private void TalkNpc(CommandResult result, PlayerState player, string argument)
        {
            if (TryTalkAmbient(result, player, argument))
            {
                return;
            }

            if (!string.IsNullOrWhiteSpace(argument) && FindTrainer(player, argument) == null)
            {
                var npc = TargetResolver.Resolve(NpcsHere(player), TargetResolver.MonsterIds, argument, Lang(player));
                if (npc.Success && npc.Value != null)
                {
                    var lang = Lang(player);
                    var template = Content.FindTemplate(npc.Value.TemplateId);
                    var description = template == null ? "" : (Loc.IsChinese(lang) ? template.ZhDescription : template.Description);
                    if (!string.IsNullOrWhiteSpace(description))
                        result.Add(player.Name, ColorMarkup.Wrap("npc", description));
                    result.Add(player.Name, ColorMarkup.Wrap("npc", Loc.T(lang, "npc.trainer.nod")));
                    return;
                }
            }

            ShowTrainer(result, player, argument, false);
        }

        private bool TryAskTrainer(CommandResult result, PlayerState player, string argument)
        {
            string target;
            string rest;
            SplitFirst(argument ?? "", out target, out rest);
            var npc = FindTrainer(player, target);
            if (npc == null)
            {
                return false;
            }

            if (string.Equals(rest.Trim(), "join", StringComparison.OrdinalIgnoreCase))
            {
                JoinTrainer(result, player, target, "");
                return true;
            }

            ShowTrainer(result, player, target, true);
            return true;
        }

        private bool TryJoinTrainer(CommandResult result, PlayerState player, string argument)
        {
            if (string.IsNullOrWhiteSpace(argument))
            {
                return false;
            }

            string target;
            string branch;
            SplitFirst(argument.Trim(), out target, out branch);
            if (FindTrainer(player, target) == null)
            {
                return false;
            }

            JoinTrainer(result, player, target, branch.Trim());
            return true;
        }

        private void ShowTrainer(CommandResult result, PlayerState player, string argument, bool fromAsk)
        {
            var npc = FindTrainer(player, string.IsNullOrWhiteSpace(argument) ? "trainer" : argument);
            if (npc == null)
            {
                if (!fromAsk)
                {
                    result.Add(player.Name, Loc.T(Lang(player), "error.noTrainer"));
                    result.Ok = false;
                }

                return;
            }

            var template = Content.FindTemplate(npc.TemplateId);
            var cls = ClassCatalogLive.Current.FindClass(template != null ? template.ClassId : "");
            if (cls == null)
            {
                var description = template == null ? "" : (Loc.IsChinese(Lang(player)) ? template.ZhDescription : template.Description);
                if (!fromAsk && !string.IsNullOrWhiteSpace(description))
                {
                    result.Add(player.Name, ColorMarkup.Wrap("npc", description));
                    result.Add(player.Name, ColorMarkup.Wrap("npc", Loc.T(Lang(player), "npc.trainer.nod")));
                    return;
                }

                result.Add(player.Name, Loc.T(Lang(player), "error.noTrainer"));
                result.Ok = false;
                return;
            }

            result.Add(player.Name, TrainerSummary(player, npc, cls));
        }

        private void JoinTrainer(CommandResult result, PlayerState player, string argument, string branch = "")
        {
            var npc = FindTrainer(player, argument);
            if (npc == null)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.noTrainer"));
                result.Ok = false;
                return;
            }

            var template = Content.FindTemplate(npc.TemplateId);
            var cls = ClassCatalogLive.Current.FindClass(template != null ? template.ClassId : "");
            if (cls == null)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.noTrainer"));
                result.Ok = false;
                return;
            }

            CharacterStats.Ensure(player.Character);
            var catalog = ClassCatalogLive.Current;
            var current = catalog.FindClass(player.Character.ClassId) ?? catalog.Default();
            var sameRoot = !string.IsNullOrWhiteSpace(current.RootId) &&
                           string.Equals(current.RootId, cls.RootId, StringComparison.OrdinalIgnoreCase);

            // Handle 30 / 60 / 90 specialist or balanced advancement when already on this trainer's class line
            if (sameRoot && !string.Equals(current.Id, catalog.DefaultClass, StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(current.AdvanceSpecialist) && string.IsNullOrWhiteSpace(current.AdvanceBalanced))
                {
                    result.Add(player.Name, Loc.T(Lang(player), "error.classAdvanceMax"));
                    result.Ok = false;
                    return;
                }

                var specCls = catalog.FindClass(current.AdvanceSpecialist);
                var balCls = catalog.FindClass(current.AdvanceBalanced);
                var nextTier = specCls != null ? specCls.Tier : (balCls != null ? balCls.Tier : 30);
                if (player.Character.Level < nextTier)
                {
                    result.Add(player.Name, Loc.F(Lang(player), "error.classAdvanceLevel", nextTier));
                    result.Ok = false;
                    return;
                }

                ClassDef? chosen = null;
                if (string.Equals(branch, "specialist", StringComparison.OrdinalIgnoreCase) || string.Equals(branch, "spec", StringComparison.OrdinalIgnoreCase))
                    chosen = specCls;
                else if (string.Equals(branch, "balanced", StringComparison.OrdinalIgnoreCase) || string.Equals(branch, "bal", StringComparison.OrdinalIgnoreCase))
                    chosen = balCls;

                if (chosen == null)
                {
                    var sName = specCls != null ? (Loc.IsChinese(Lang(player)) ? specCls.Zh : specCls.En) : "-";
                    var bName = balCls != null ? (Loc.IsChinese(Lang(player)) ? balCls.Zh : balCls.En) : "-";
                    result.Add(player.Name, Loc.F(Lang(player), "error.classAdvanceChoice", argument, sName, bName));
                    result.Ok = false;
                    return;
                }

                var fee = Math.Max(0, catalog.AdvanceGold);
                if (fee > 0 && player.Character.Gold < fee)
                {
                    result.Add(player.Name, Loc.F(Lang(player), "error.noGold", fee));
                    result.Ok = false;
                    return;
                }

                player.Character.Gold -= fee;
                player.Character.ClassId = chosen.Id;
                player.Character.ClassJoined = true;
                var chosenName = Loc.IsChinese(Lang(player)) ? chosen.Zh : chosen.En;
                result.Add(player.Name, Loc.F(Lang(player), "ok.classJoin", chosenName, fee));
                return;
            }

            if (string.Equals(player.Character.ClassId, cls.Id, StringComparison.OrdinalIgnoreCase))
            {
                result.Add(player.Name, Loc.F(Lang(player), "error.alreadyClass", Loc.IsChinese(Lang(player)) ? cls.Zh : cls.En));
                result.Ok = false;
                return;
            }

            var first = !player.Character.ClassJoined ||
                        string.Equals(player.Character.ClassId, catalog.DefaultClass, StringComparison.OrdinalIgnoreCase);
            if (!first || !catalog.FirstJoinFree)
            {
                if (player.Character.Level < catalog.ChangeMinLevel)
                {
                    result.Add(player.Name, Loc.F(Lang(player), "error.classLevel", catalog.ChangeMinLevel));
                    result.Ok = false;
                    return;
                }

                if (player.Character.Gold < catalog.ChangeGold)
                {
                    result.Add(player.Name, Loc.F(Lang(player), "error.noGold", catalog.ChangeGold));
                    result.Ok = false;
                    return;
                }

                player.Character.Gold -= catalog.ChangeGold;
            }

            player.Character.ClassId = cls.Id;
            player.Character.ClassJoined = true;
            var name = Loc.IsChinese(Lang(player)) ? cls.Zh : cls.En;
            result.Add(player.Name, Loc.F(Lang(player), "ok.classJoin", name, first && catalog.FirstJoinFree ? 0 : catalog.ChangeGold));
        }

        private void HandleClassAdmin(CommandResult result, PlayerState player, string argument)
        {
            string verb;
            string rest;
            SplitFirst(argument ?? "", out verb, out rest);
            if (string.IsNullOrWhiteSpace(verb))
            {
                CharacterStats.Ensure(player.Character);
                var cls = ClassCatalogLive.Current.FindClass(player.Character.ClassId) ?? ClassCatalogLive.Current.Default();
                result.Add(player.Name, Loc.F(Lang(player), "ok.classSelf", Loc.IsChinese(Lang(player)) ? cls.Zh : cls.En));
                result.Add(player.Name, Loc.T(Lang(player), "help.class"));
                return;
            }

            if (!string.Equals(verb, "set", StringComparison.OrdinalIgnoreCase))
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.classSyntax"));
                result.Ok = false;
                return;
            }

            if (!RequireAdmin(result, player))
            {
                return;
            }

            string who;
            string className;
            SplitFirst(rest, out who, out className);
            var target = Find(who);
            var clsSet = ClassCatalogLive.Current.FindClass(className);
            if (target == null || clsSet == null)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.classSet"));
                result.Ok = false;
                return;
            }

            CharacterStats.Ensure(target.Character);
            target.Character.ClassId = clsSet.Id;
            target.Character.ClassJoined = !string.Equals(clsSet.Id, ClassCatalogLive.Current.DefaultClass, StringComparison.OrdinalIgnoreCase);
            result.Add(player.Name, Loc.F(Lang(player), "ok.classSet", target.Name, clsSet.En));
            if (!string.Equals(target.Name, player.Name, StringComparison.OrdinalIgnoreCase))
            {
                result.Add(target.Name, Loc.F(Lang(target), "ok.classJoin", Loc.IsChinese(Lang(target)) ? clsSet.Zh : clsSet.En, 0));
            }
        }

        private string TrainerSummary(PlayerState player, MonsterSpawn npc, ClassDef cls)
        {
            var lang = Lang(player);
            var catalog = ClassCatalogLive.Current;
            var sb = new StringBuilder();
            var npcName = Loc.IsChinese(lang) && !string.IsNullOrWhiteSpace(Content.FindTemplate(npc.TemplateId)?.Zh)
                ? Content.FindTemplate(npc.TemplateId)!.Zh
                : npc.Name;
            sb.AppendLine(Loc.F(lang, "class.trainer", npcName, Loc.IsChinese(lang) ? cls.Zh : cls.En, cls.Id));
            sb.AppendLine(Loc.F(lang, "class.growth", cls.MaxGainPerLevel));
            foreach (var attr in catalog.Attributes)
            {
                var chance = catalog.GrowthChance(cls, attr.Id);
                var label = Loc.IsChinese(lang) ? attr.NameZh : attr.NameEn;
                sb.AppendLine(Loc.F(lang, "class.growthLine", label, (int)Math.Round(chance * 100), cls.MaxGainPerLevel));
            }

            var first = !player.Character.ClassJoined ||
                        string.Equals(player.Character.ClassId, catalog.DefaultClass, StringComparison.OrdinalIgnoreCase);
            if (first && catalog.FirstJoinFree)
            {
                sb.Append(Loc.T(lang, "class.joinFree"));
            }
            else
            {
                sb.Append(Loc.F(lang, "class.joinCost", catalog.ChangeMinLevel, catalog.ChangeGold));
            }

            return sb.ToString().TrimEnd();
        }

        private MonsterSpawn? FindTrainer(PlayerState player, string argument)
        {
            var npcs = NpcsHere(player).Where(n =>
            {
                var template = Content.FindTemplate(n.TemplateId);
                return template != null && !string.IsNullOrWhiteSpace(template.ClassId);
            }).ToList();
            if (npcs.Count == 0)
            {
                return null;
            }

            var match = TargetResolver.Resolve(npcs, TrainerIds, string.IsNullOrWhiteSpace(argument) ? npcs[0].TemplateId : argument, Lang(player));
            return match.Success ? match.Value : null;
        }

        private static IEnumerable<string> TrainerIds(MonsterSpawn npc)
        {
            foreach (var id in TargetResolver.MonsterIds(npc))
            {
                yield return id;
            }

            yield return "trainer";
        }

        private bool RefuseRequirements(CommandResult result, PlayerState player, Item item)
        {
            CharacterStats.Ensure(player.Character);
            if (!item.RequirementsSet)
            {
                CharacterStats.AssignRequirements(item);
            }

            if (!ClassCatalogLive.Current.Allows(player.Character, item))
            {
                result.Add(player.Name, Loc.F(Lang(player), "error.classGear", ClassCatalogLive.Current.RestrictionText(item, Lang(player))));
                result.Ok = false;
                return true;
            }

            var unmet = CharacterStats.Unmet(player.Character, item, Lang(player));
            if (unmet.Count == 0)
            {
                return false;
            }

            result.Add(player.Name, Loc.F(Lang(player), "error.requirements", string.Join("; ", unmet)));
            result.Ok = false;
            return true;
        }

        private void ApplyLevelGrowth(CommandResult result, PlayerState player)
        {
            var catalog = ClassCatalogLive.Current;
            CharacterStats.Ensure(player.Character);
            var cls = catalog.FindClass(player.Character.ClassId) ?? catalog.Default();
            CharacterStats.RecordLevelClass(player.Character, cls.Id);
            var gains = new List<string>();
            foreach (var attr in catalog.Attributes)
            {
                var id = CharacterStats.NormalizeId(attr.Id);
                var gain = catalog.RollGain(_state.Rng, cls, id);
                if (gain <= 0)
                {
                    continue;
                }

                CharacterStats.Add(player.Character, id, gain);
                var label = Loc.IsChinese(Lang(player)) ? attr.En : attr.En;
                if (Loc.IsChinese(Lang(player)))
                {
                    label = attr.Zh;
                }

                gains.Add(label + " +" + gain);
            }

            player.Character.MaxHp += Math.Max(1, cls.HpPerLevel);
            player.Character.Hp = player.Character.MaxHp + player.Character.GearHpBonus;
            player.Character.MaxMana += Math.Max(0, cls.ManaPerLevel);
            player.Character.Mana = player.Character.MaxMana;
            player.Character.BaseAtk += Math.Max(0, cls.AtkPerLevel);
            player.Character.BaseDef += Math.Max(0, cls.DefPerLevel);
            var gainText = gains.Count == 0 ? Loc.T(Lang(player), "ok.levelNoGain") : string.Join(", ", gains);
            result.Add(player.Name, Loc.F(Lang(player), "ok.level", player.Character.Level, gainText));
        }

        private void ApplyDeath(CommandResult result, PlayerState player)
        {
            if (IsGod(player))
            {
                RestoreGod(player);
                return;
            }

            var catalog = ClassCatalogLive.Current;
            CharacterStats.Ensure(player.Character);
            var lost = catalog.LevelsLostOnDeath(player.Character.Level);
            var before = SnapshotAttrs(player.Character);
            for (var i = 0; i < lost; i++)
            {
                CharacterStats.ReverseLevel(player.Character, _state.Rng);
                player.Character.Level = Math.Max(catalog.DeathMinLevel, player.Character.Level - 1);
            }

            player.Character.Exp = 0;
            player.Character.Deaths++;
            player.Character.Hp = Math.Max(1, player.Character.MaxHp / 2);
            player.Character.Mana = Math.Min(player.Character.Mana, player.Character.MaxMana);
            result.Add(player.Name, Loc.F(Lang(player), "ok.deathLoss", lost, player.Character.Level, player.Character.Deaths, AttrDelta(player, before)));
        }

        private static Dictionary<string, int> SnapshotAttrs(Character c)
        {
            return CharacterStats.Snapshot(c);
        }

        private string AttrDelta(PlayerState player, Dictionary<string, int> before)
        {
            var parts = new List<string>();
            foreach (var attr in ClassCatalogLive.Current.Attributes)
            {
                var id = CharacterStats.NormalizeId(attr.Id);
                if (!CharacterStats.TryGetValue(before, id, out var previous))
                {
                    continue;
                }

                var now = CharacterStats.Get(player.Character, id);
                var delta = now - previous;
                if (delta == 0)
                {
                    continue;
                }

                var label = Loc.IsChinese(Lang(player)) ? attr.Zh : attr.En;
                parts.Add(label + " " + delta);
            }

            return parts.Count == 0 ? Loc.T(Lang(player), "ok.deathNoLoss") : string.Join(", ", parts);
        }
    }
}
