using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Core
{
    public sealed partial class GameWorld
    {
        private void RollSpawn(MonsterSpawn spawn)
        {
            if (spawn == null)
            {
                return;
            }

            var template = Content.FindTemplate(spawn.TemplateId);
            if (string.Equals(spawn.Kind, "npc", StringComparison.OrdinalIgnoreCase) ||
                (template != null && !template.IsMonster))
            {
                spawn.Kind = "npc";
                EffectRuntime.RollCreature(_state.Rng, spawn);
                if (IsProvokableNpc(spawn))
                {
                    // Keep the concealed strength of town NPCs.
                    spawn.Atk = Math.Max(spawn.Atk, 1100);
                }
                return;
            }

            EffectRuntime.RollCreature(_state.Rng, spawn);
        }

        private void UnlockChest(CommandResult result, PlayerState player, string argument)
        {
            var chests = ChestsHere(player);
            var match = TargetResolver.Resolve(chests, TargetResolver.ChestIds, string.IsNullOrWhiteSpace(argument) ? "chest" : argument, Lang(player));
            if (!match.Success || match.Value == null)
            {
                result.Add(player.Name, chests.Count == 0 ? Loc.T(Lang(player), "error.noChestHere") : match.Error);
                result.Ok = false;
                return;
            }

            var chest = match.Value;
            if (!EffectRuntime.HasModifier(chest.Modifiers, "locked"))
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.notLocked"));
                result.Ok = false;
                return;
            }

            if (chest.Unlocked)
            {
                result.Add(player.Name, Loc.T(Lang(player), "ok.alreadyUnlocked"));
                return;
            }

            var keyId = EffectRuntime.UnlockItem(chest);
            var key = player.Character.Inventory.FirstOrDefault(i => string.Equals(i.ShortId, keyId, StringComparison.OrdinalIgnoreCase));
            if (key == null)
            {
                result.Add(player.Name, Loc.F(Lang(player), "error.needKey", keyId));
                result.Ok = false;
                return;
            }

            chest.Unlocked = true;
            EffectRuntime.RevealHidden(chest.Modifiers);
            result.Add(player.Name, Loc.F(Lang(player), "ok.unlocked", ColorMarkup.Strip(EntityLabel.Chest(chest, Lang(player), 1, 1))));
        }

        private void CastSpell(CommandResult result, PlayerState player, string argument)
        {
            string spellName;
            string targetName;
            SplitFirst(argument ?? "", out spellName, out targetName);
            if (TryCastSpatial(result, player, spellName, targetName)) return;
            var spell = EffectCatalog.Enchantments.FindSpell(spellName);
            if (spell == null)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.unknownSpell"));
                result.Ok = false;
                return;
            }

            if (player.Character.Mana < spell.ManaCost)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.noMana"));
                result.Ok = false;
                return;
            }

            player.Character.Mana -= spell.ManaCost;
            if (player.Character.Statuses == null) player.Character.Statuses = new List<ActiveStatus>();
            if (spell.TargetSelf || string.IsNullOrWhiteSpace(targetName))
            {
                EffectRuntime.ApplyStatus(player.Character.Statuses, spell.StatusId, _state.Clock.NowMs);
                SyncBattleStatuses(player);
                result.Add(player.Name, Loc.F(Lang(player), "ok.cast", spell.En, player.Character.Name));
                return;
            }

            if (player.BattleId != null && _state.Battles.ContainsKey(player.BattleId))
            {
                var battle = _state.Battles[player.BattleId];
                var self = battle.FindUnit(player.Name);
                string error;
                var foe = self == null ? null : BattleEngine.FindTarget(battle, self, targetName, null, null, Lang(player), out error);
                if (foe == null)
                {
                    player.Character.Mana += spell.ManaCost;
                    result.Add(player.Name, Loc.T(Lang(player), "error.noMatch"));
                    result.Ok = false;
                    return;
                }

                RefreshCombatLevels(battle);
                var casterStats = player.Character;
                var status = EffectCatalog.Enchantments.FindStatus(spell.StatusId);
                if (status != null && status.Negative &&
                    OutmatchedRules.IsOutmatched(Outmatched, casterStats.Level, casterStats.Level, casterStats.TotalAtk,
                        foe.Level, foe.Power, foe.Def))
                {
                    result.Add(player.Name, Loc.F(Lang(player), "battle.outmatched.self", player.Name, BattleEngine.Display(foe, Lang(player))));
                    return;
                }
                if (foe.Statuses == null) foe.Statuses = new List<ActiveStatus>();
                EffectRuntime.ApplyStatus(foe.Statuses, spell.StatusId, _state.Clock.NowMs);
                result.Add(player.Name, Loc.F(Lang(player), "ok.cast", spell.En, foe.DisplayName));
                return;
            }

            player.Character.Mana += spell.ManaCost;
            result.Add(player.Name, Loc.T(Lang(player), "error.needTarget"));
            result.Ok = false;
        }

        private void SocketGem(CommandResult result, PlayerState player, string argument)
        {
            Item gem;
            Item gear;
            if (!TrySplitOwned(player, argument, out gem, out gear) || string.IsNullOrWhiteSpace(gem.GemId))
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.socketSyntax"));
                result.Ok = false;
                return;
            }

            if (gear.Kind != ItemKind.Weapon && gear.Kind != ItemKind.Armor)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.noSocket"));
                result.Ok = false;
                return;
            }

            if (gear.Sockets == null) gear.Sockets = new List<string>();
            var slot = gear.Sockets.FindIndex(string.IsNullOrWhiteSpace);
            if (slot < 0)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.socketsFull"));
                result.Ok = false;
                return;
            }

            gear.Sockets[slot] = (string.IsNullOrWhiteSpace(gem.GemTier) ? "normal" : gem.GemTier) + ":" + gem.GemId;
            player.Character.Inventory.Remove(gem);
            EffectRuntime.RecomputeItem(gear);
            RefreshGear(player);
            result.Add(player.Name, Loc.F(Lang(player), "ok.socket", ColoredItemText(gem, Lang(player)), ColoredItemText(gear, Lang(player))));
        }

        private void UnsocketGem(CommandResult result, PlayerState player, string argument)
        {
            var gear = FindOwned(player, argument);
            if (gear == null || gear.Sockets == null)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.noItem"));
                result.Ok = false;
                return;
            }

            var slot = gear.Sockets.FindIndex(s => !string.IsNullOrWhiteSpace(s));
            if (slot < 0)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.noGem"));
                result.Ok = false;
                return;
            }

            var cost = Math.Max(0, EffectCatalog.Gems.UnsocketGoldCost);
            if (player.Character.Gold < cost)
            {
                result.Add(player.Name, Loc.F(Lang(player), "error.noGold", cost));
                result.Ok = false;
                return;
            }

            player.Character.Gold -= cost;
            string gemId;
            string tierId;
            EffectRuntime.SplitSocket(gear.Sockets[slot], out gemId, out tierId);
            gear.Sockets[slot] = "";
            if (!EffectCatalog.Gems.UnsocketDestroysGem)
            {
                player.Character.Inventory.Add(EffectRuntime.MakeGem(_state.Rng, gemId));
            }

            EffectRuntime.RecomputeItem(gear);
            RefreshGear(player);
            result.Add(player.Name, Loc.F(Lang(player), "ok.unsocket", ColoredItemText(gear, Lang(player))));
        }

        private void ReadScroll(CommandResult result, PlayerState player, string argument)
        {
            Item scroll;
            Item gear;
            if (!TrySplitOwned(player, argument, out scroll, out gear) || string.IsNullOrWhiteSpace(scroll.ScrollKind))
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.readSyntax"));
                result.Ok = false;
                return;
            }

            if (string.Equals(scroll.ScrollKind, "enchant", StringComparison.OrdinalIgnoreCase))
            {
                ApplyEnchantScroll(result, player, scroll, gear);
                return;
            }

            if (string.Equals(scroll.ScrollKind, "upgrade", StringComparison.OrdinalIgnoreCase))
            {
                ApplyUpgradeScroll(result, player, scroll, gear);
                return;
            }

            result.Add(player.Name, Loc.T(Lang(player), "error.notScroll"));
            result.Ok = false;
        }

        private void ShowChance(CommandResult result, PlayerState player, string argument)
        {
            Item scroll;
            Item gear;
            if (!TrySplitOwned(player, argument, out scroll, out gear) ||
                !string.Equals(scroll.ScrollKind, "upgrade", StringComparison.OrdinalIgnoreCase))
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.chanceSyntax"));
                result.Ok = false;
                return;
            }

            var chance = UpgradeChance(scroll, gear);
            result.Add(player.Name, Loc.F(Lang(player), "ok.chance", ColoredItemText(scroll, Lang(player)), ColoredItemText(gear, Lang(player)), (int)Math.Round(chance * 100)));
        }

        private void RescueItem(CommandResult result, PlayerState player, string argument)
        {
            if (player.Character.Area != AreaKind.Town || player.Character.TownRoom != TownRoom.Tavern)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.shopTavern"));
                result.Ok = false;
                return;
            }

            var item = FindOwned(player, argument);
            if (item == null || !item.Anomaly)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.notAnomaly"));
                result.Ok = false;
                return;
            }

            var fee = EffectCatalog.Upgrades.RescueFee(EffectCatalog.Quality.RankOf(item.QualityId), item.UpgradeLevel);
            if (player.Character.Gold < fee)
            {
                result.Add(player.Name, Loc.F(Lang(player), "error.noGold", fee));
                result.Ok = false;
                return;
            }

            player.Character.Gold -= fee;
            item.Anomaly = false;
            item.Warped = false;
            item.QuirkyProperty = null;
            item.Skills = new List<string>();
            item.Classes = item.OriginalClasses != null ? new List<string>(item.OriginalClasses) : new List<string>();
            item.OriginalClasses = new List<string>();
            EffectRuntime.RecomputeItem(item);
            RefreshGear(player);
            if (!ClassCatalogLive.Current.Allows(player.Character, item))
            {
                UnequipIf(player, item);
            }

            result.Add(player.Name, Loc.F(Lang(player), "ok.rescued", ColoredItemText(item, Lang(player)), fee));
        }

        private void ApplyEnchantScroll(CommandResult result, PlayerState player, Item scroll, Item gear)
        {
            var ench = EffectCatalog.Enchantments.FindEnchantment(scroll.ScrollEnchantId);
            if (ench == null || !ench.AppliesTo(gear.Kind == ItemKind.Weapon ? "weapon" : gear.Kind == ItemKind.Armor ? "armor" : "misc"))
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.badEnchant"));
                result.Ok = false;
                return;
            }

            if (gear.Enchantments == null) gear.Enchantments = new List<AppliedEnchantment>();
            if (gear.Enchantments.Any(e => string.Equals(e.Id, ench.Id, StringComparison.OrdinalIgnoreCase)))
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.alreadyEnchanted"));
                result.Ok = false;
                return;
            }

            if (gear.Enchantments.Count >= EffectRuntime.EnchantSlots(gear))
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.enchantFull"));
                result.Ok = false;
                return;
            }

            gear.Enchantments.Add(new AppliedEnchantment { Id = ench.Id, Power = EffectCatalog.Quality.EnchantPowerOf(scroll.QualityId) });
            player.Character.Inventory.Remove(scroll);
            EffectRuntime.RecomputeItem(gear);
            RefreshGear(player);
            result.Add(player.Name, Loc.F(Lang(player), "ok.enchanted", ColoredItemText(gear, Lang(player)), (Loc.IsChinese(Lang(player)) ? ench.Zh : ench.En)));
        }

        private void ApplyUpgradeScroll(CommandResult result, PlayerState player, Item scroll, Item gear)
        {
            var want = gear.Kind == ItemKind.Weapon ? "weapon" : gear.Kind == ItemKind.Armor ? "armor" : "";
            if (!string.Equals(scroll.ScrollGear, want, StringComparison.OrdinalIgnoreCase))
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.badUpgrade"));
                result.Ok = false;
                return;
            }

            if (EffectCatalog.Upgrades.AtCap(gear.UpgradeLevel))
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.upgradeCap"));
                result.Ok = false;
                return;
            }

            player.Character.Inventory.Remove(scroll);
            var anomalyChance = EffectCatalog.Upgrades.RollAnomalyChance(_state.Rng);
            if (_state.Rng.NextDouble() < anomalyChance)
            {
                MakeAnomaly(gear);
                if (!ClassCatalogLive.Current.Allows(player.Character, gear))
                {
                    UnequipIf(player, gear);
                }

                result.Add(player.Name, Loc.F(Lang(player), "ok.anomaly", ColoredItemText(gear, Lang(player))));
                return;
            }

            var chance = UpgradeChance(scroll, gear);
            if (_state.Rng.NextDouble() < chance)
            {
                gear.UpgradeLevel = UpgradeCatalog.ClampLevel(gear.UpgradeLevel + 1L);
                EffectRuntime.RecomputeItem(gear);
                RefreshGear(player);
                result.Add(player.Name, Loc.F(Lang(player), "ok.upgraded", ColoredItemText(gear, Lang(player))));
                return;
            }

            if (EffectCatalog.Upgrades.BreakOnFail)
            {
                player.Character.Inventory.Remove(gear);
                UnequipIf(player, gear);
                result.Add(player.Name, Loc.F(Lang(player), "ok.upgradeBroke", ColoredItemText(gear, Lang(player))));
                return;
            }

            if (EffectCatalog.Upgrades.DropLevelOnFail)
            {
                gear.UpgradeLevel = UpgradeCatalog.ClampLevel(gear.UpgradeLevel - 1L);
                EffectRuntime.RecomputeItem(gear);
                RefreshGear(player);
            }

            result.Add(player.Name, Loc.F(Lang(player), "ok.upgradeFail", ColoredItemText(gear, Lang(player))));
        }

        private double UpgradeChance(Item scroll, Item gear)
        {
            return EffectCatalog.Upgrades.ChanceForGrades(
                gear.UpgradeLevel + 1,
                EffectCatalog.Quality.RankOf(scroll.QualityId),
                EffectCatalog.Quality.RankOf(gear.QualityId));
        }

        private void MakeAnomaly(Item gear)
        {
            if (gear.OriginalClasses == null || gear.OriginalClasses.Count == 0)
            {
                gear.OriginalClasses = gear.Classes != null ? new List<string>(gear.Classes) : new List<string>();
            }

            gear.Warped = false;
            gear.Anomaly = true;
            gear.Skills = RollAnomalySkills();
            gear.QuirkyProperty = RollAnomalyQuirkyProperty(_state.Rng, _state.Content.QuirkyStatuses);
            gear.Classes = EffectCatalog.Upgrades.RollAnomalyClasses(_state.Rng, ClassCatalogLive.Current);
        }

        private List<string> RollAnomalySkills()
        {
            var picked = new List<string>();
            var catalog = EffectCatalog.Skills;
            if (catalog.Skills == null || catalog.Skills.Count == 0)
            {
                return picked;
            }

            var min = Math.Max(1, EffectCatalog.Upgrades.AnomalySkillMin);
            var max = Math.Max(min, EffectCatalog.Upgrades.AnomalySkillMax);
            var count = min + (max > min ? _state.Rng.Next(max - min + 1) : 0);
            for (var n = 0; n < count; n++)
            {
                var skill = PickSkill(catalog, picked);
                if (skill == null) break;
                picked.Add(skill.Id);
            }

            return picked;
        }

        private SkillDef? PickSkill(SkillCatalog catalog, List<string> used)
        {
            var total = 0;
            var pool = new List<SkillDef>();
            foreach (var skill in catalog.Skills)
            {
                if (used.Contains(skill.Id)) continue;
                var rarity = catalog.FindRarity(skill.Rarity);
                var weight = rarity != null ? rarity.Weight : Math.Max(1, skill.Weight);
                pool.Add(skill);
                total += weight;
            }

            if (pool.Count == 0 || total <= 0) return null;
            var roll = _state.Rng.Next(total);
            foreach (var skill in pool)
            {
                var rarity = catalog.FindRarity(skill.Rarity);
                roll -= rarity != null ? rarity.Weight : Math.Max(1, skill.Weight);
                if (roll < 0) return skill;
            }

            return pool[pool.Count - 1];
        }

        private bool TrySplitOwned(PlayerState player, string argument, out Item left, out Item right)
        {
            left = null!;
            right = null!;
            var text = (argument ?? "").Trim();
            var parts = text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            for (var i = 1; i < parts.Length; i++)
            {
                var a = string.Join(" ", parts, 0, i);
                var b = string.Join(" ", parts, i, parts.Length - i);
                var first = FindOwned(player, a);
                var second = FindOwned(player, b);
                if (first != null && second != null && !ReferenceEquals(first, second))
                {
                    left = first;
                    right = second;
                    return true;
                }
            }

            return false;
        }

        private Item? FindOwned(PlayerState player, string argument)
        {
            var owned = OwnedItems(player);
            var match = TargetResolver.Resolve(owned, TargetResolver.ItemIds, argument, Lang(player));
            return match.Success ? match.Value : null;
        }

        private static List<Item> OwnedItems(PlayerState player)
        {
            var list = new List<Item>(player.Character.Inventory);
            if (player.Character.Weapon != null && !list.Contains(player.Character.Weapon)) list.Add(player.Character.Weapon);
            if (player.Character.Armor != null && !list.Contains(player.Character.Armor)) list.Add(player.Character.Armor);
            return list;
        }

        private void UnequipIf(PlayerState player, Item item)
        {
            if (ReferenceEquals(player.Character.Weapon, item)) player.Character.Weapon = null;
            if (ReferenceEquals(player.Character.Armor, item)) player.Character.Armor = null;
            RefreshGear(player);
        }

        private void RefreshGear(PlayerState player)
        {
            player.Character.GearHpBonus = EffectRuntime.GearHpBonus(player.Character.Armor);
            SyncBattleGear(player);
        }

        private void SyncBattleStatuses(PlayerState player)
        {
            if (player.BattleId == null || !_state.Battles.ContainsKey(player.BattleId)) return;
            var unit = _state.Battles[player.BattleId].FindUnit(player.Name);
            if (unit != null) unit.Statuses = player.Character.Statuses;
        }

        private void PulseSkills(CommandResult result, PlayerState player, string trigger)
        {
            var ctx = ContextFor(player);
            var ids = EquippedSkills(player);
            if (SkillEngine.RunTrigger(ids, trigger, ctx) <= 0) return;
            ApplyContext(player, ctx);
            if (!string.IsNullOrWhiteSpace(ctx.Log.ToString()))
            {
                result.Add(player.Name, Loc.F(Lang(player), "ok.skill", ctx.Log.ToString().Trim()));
            }
        }

        private static List<string> EquippedSkills(PlayerState player)
        {
            var ids = new List<string>();
            AddSkills(ids, player.Character.Weapon);
            AddSkills(ids, player.Character.Armor);
            return ids;
        }

        private static void AddSkills(List<string> ids, Item? item)
        {
            if (item == null || !item.Anomaly || item.Skills == null) return;
            ids.AddRange(item.Skills);
        }

        private SkillContext ContextFor(PlayerState player)
        {
            return new SkillContext
            {
                Rng = _state.Rng,
                NowMs = _state.Clock.NowMs,
                Hp = player.Character.Hp,
                MaxHp = player.Character.MaxHp + player.Character.GearHpBonus,
                TargetHp = 12,
                Mana = player.Character.Mana,
                Gold = player.Character.Gold,
                Xp = player.Character.Exp,
                Statuses = player.Character.Statuses ?? new List<ActiveStatus>()
            };
        }

        private void ApplyContext(PlayerState player, SkillContext ctx)
        {
            player.Character.Hp = Math.Max(1, Math.Min(player.Character.MaxHp + player.Character.GearHpBonus, ctx.Hp));
            player.Character.Mana = Math.Max(0, ctx.Mana);
            player.Character.Gold = Math.Max(0, ctx.Gold);
            player.Character.Exp = Math.Max(0, ctx.Xp);
            player.Character.Statuses = ctx.Statuses;
            RestoreGod(player);
        }
    }
}
