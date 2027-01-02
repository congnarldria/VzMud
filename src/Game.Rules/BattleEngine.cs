using System;
using System.Collections.Generic;
using System.Text;

namespace Game.Core
{
    /// <summary>
    /// Real-time room combat. Units share a room, pick targets, and swing on the server heartbeat.
    /// There are no turns, phases, or battle-grid moves.
    /// </summary>
    public static class BattleEngine
    {
        public const int DefaultWidth = 1;
        public const int DefaultHeight = 1;

        public static BattleState CreatePartyVsMonsters(
            IList<Character> party,
            IList<MonsterSpawn> monsters,
            int tileX,
            int tileY,
            int depth)
        {
            var battle = NewRoom();
            battle.TileX = tileX;
            battle.TileY = tileY;
            battle.Depth = depth;
            PlaceParty(battle, party, BattleSide.Party, 0);
            PlaceMonsters(battle, monsters);
            AssignDefaultTargets(battle);
            return battle;
        }

        public static BattleState CreateArena(IList<Character> sideA, IList<Character> sideB)
        {
            var battle = NewRoom();
            battle.IsArena = true;
            PlaceParty(battle, sideA, BattleSide.Party, 0);
            PlaceParty(battle, sideB, BattleSide.Foe, 1);
            foreach (var c in sideA)
            {
                if (!battle.PartyNames.Contains(c.Name))
                {
                    battle.PartyNames.Add(c.Name);
                }
            }

            foreach (var c in sideB)
            {
                battle.FoePlayerNames.Add(c.Name);
            }

            AssignDefaultTargets(battle);
            return battle;
        }

        public static void ArmHeartbeat(BattleState battle, long nowMs, int intervalMs)
        {
            foreach (var unit in battle.Units)
            {
                unit.NextAttackMs = nowMs + intervalMs;
                unit.NextItemMs = 0;
                unit.NextFleeMs = 0;
            }
        }

        public static string ResolveAttack(BattleState battle, BattleUnit attacker, BattleUnit defender, string lang)
        {
            return ResolveAttack(battle, attacker, defender, lang, false, out _);
        }

        internal static string ResolveAttack(BattleState battle, BattleUnit attacker, BattleUnit defender, string lang, bool protectDefender, out int dealt)
        {
            dealt = 0;
            if (battle.Phase == BattlePhase.Ended)
            {
                return Loc.T(lang, "battle.ended");
            }

            if (!attacker.Alive)
            {
                return Loc.T(lang, "battle.downAtk");
            }

            if (defender == null || !defender.Alive)
            {
                return Loc.T(lang, "battle.noTarget");
            }

            if (defender.Side == attacker.Side)
            {
                return Loc.T(lang, "battle.ally");
            }

            var dmg = OutmatchedRules.IsOutmatched(battle, attacker, defender)
                ? 0
                : Math.Max(1, attacker.Atk - defender.Def);
            var hpBefore = defender.Hp;
            defender.Hp -= dmg;
            if (defender.Hp < 0)
            {
                defender.Hp = 0;
            }

            dealt = Math.Max(0, hpBefore - defender.Hp);
            if (protectDefender)
            {
                // Count the full incoming hit, then restore before checking whether the battle ended.
                dealt = dmg;
                defender.Hp = Math.Max(1, defender.MaxHp);
            }

            var text = dmg == 0
                ? Loc.F(lang, "battle.outmatched.other", Display(attacker, lang), Display(defender, lang))
                : Loc.F(lang, "battle.hit", Display(attacker, lang), Display(defender, lang), dmg);
            if (!defender.Alive)
            {
                text += Loc.F(lang, "battle.kill", Display(defender, lang));
            }
            else
            {
                text += Loc.F(lang, "battle.hp", Display(defender, lang), defender.Hp, defender.MaxHp);
            }

            CheckEnd(battle);
            return text;
        }

        public static void CopyCharacterLoadout(BattleUnit unit, Character c)
        {
            if (unit == null || c == null)
            {
                return;
            }

            unit.Statuses = c.Statuses ?? new List<ActiveStatus>();
            unit.Enchantments = c.Weapon != null && c.Weapon.Enchantments != null ? c.Weapon.Enchantments : new List<AppliedEnchantment>();
            unit.ArmorEnchantments = c.Armor != null && c.Armor.Enchantments != null ? c.Armor.Enchantments : new List<AppliedEnchantment>();
            unit.WeaponSockets = c.Weapon != null && c.Weapon.Sockets != null ? c.Weapon.Sockets : new List<string>();
            unit.ArmorSockets = c.Armor != null && c.Armor.Sockets != null ? c.Armor.Sockets : new List<string>();
            unit.Skills = new List<string>();
            if (c.Weapon != null && c.Weapon.Anomaly && c.Weapon.Skills != null) unit.Skills.AddRange(c.Weapon.Skills);
            if (c.Armor != null && c.Armor.Anomaly && c.Armor.Skills != null) unit.Skills.AddRange(c.Armor.Skills);
        }

        public static BattleUnit? ChooseTarget(BattleState battle, BattleUnit attacker, Random rng, bool allowSwitch)
        {
            BattleUnit? current = null;
            if (!string.IsNullOrEmpty(attacker.TargetId))
            {
                current = battle.FindUnit(attacker.TargetId!);
                if (current != null && (!current.Alive || current.Side == attacker.Side))
                {
                    current = null;
                }
            }

            var foes = LivingFoes(battle, attacker);
            if (foes.Count == 0)
            {
                attacker.TargetId = null;
                return null;
            }

            if (current != null && (!allowSwitch || rng.Next(100) >= 25))
            {
                return current;
            }

            BattleUnit pick;
            if (attacker.IsMonster && rng.Next(100) < 40)
            {
                pick = foes[rng.Next(foes.Count)];
            }
            else
            {
                pick = foes[0];
                foreach (var foe in foes)
                {
                    if (foe.Hp < pick.Hp)
                    {
                        pick = foe;
                    }
                }
            }

            attacker.TargetId = pick.Id;
            return pick;
        }

        public static void CheckEnd(BattleState battle)
        {
            var partyAlive = false;
            var foeAlive = false;
            foreach (var u in battle.Units)
            {
                if (!u.Alive)
                {
                    continue;
                }

                if (u.Side == BattleSide.Party)
                {
                    partyAlive = true;
                }
                else
                {
                    foeAlive = true;
                }
            }

            if (!partyAlive || !foeAlive)
            {
                battle.Phase = BattlePhase.Ended;
                if (partyAlive)
                {
                    battle.WinnerSide = "party";
                }
                else if (foeAlive)
                {
                    battle.WinnerSide = "foe";
                }
                else
                {
                    battle.WinnerSide = null;
                }
            }
        }

        public static BattleUnit? FindTarget(BattleState battle, BattleUnit attacker, string argument, int? x, int? y)
        {
            string error;
            return FindTarget(battle, attacker, argument, x, y, "en", out error);
        }

        public static BattleUnit? FindTarget(
            BattleState battle,
            BattleUnit attacker,
            string argument,
            int? x,
            int? y,
            string lang,
            out string error)
        {
            error = "";
            if (!string.IsNullOrWhiteSpace(argument))
            {
                var foes = LivingFoes(battle, attacker);
                var match = TargetResolver.Resolve(foes, TargetResolver.UnitIds, argument, lang);
                if (!match.Success)
                {
                    error = match.Error;
                    return null;
                }

                return match.Value;
            }

            return ChooseTarget(battle, attacker, new Random(1), false);
        }

        public static string Render(BattleState battle)
        {
            return Render(battle, "en");
        }

        public static string Render(BattleState battle, string lang)
        {
            var sb = new StringBuilder();
            var phase = battle.Phase == BattlePhase.Ended
                ? Loc.T(lang, "battle.phase.ended")
                : Loc.T(lang, "battle.phase.fighting");
            sb.AppendLine(Loc.F(lang, "battle.title", phase));
            foreach (var u in battle.Units)
            {
                if (!u.Alive)
                {
                    continue;
                }

                var target = string.IsNullOrEmpty(u.TargetId) ? null : battle.FindUnit(u.TargetId!);
                var targetName = target != null && target.Alive ? Display(target, lang) : Loc.T(lang, "battle.noTargetShort");
                if (u.ConcealedNpc)
                {
                    sb.AppendLine(Loc.F(lang, "npc.battle", Display(u, lang), targetName));
                    continue;
                }

                sb.AppendLine(Loc.F(
                    lang,
                    "battle.unit",
                    Display(u, lang),
                    u.Hp,
                    u.MaxHp,
                    targetName));
            }

            return sb.ToString().TrimEnd();
        }

        public static string Display(BattleUnit unit, string lang)
        {
            if (unit.IsMonster && unit.ConcealedNpc)
            {
                var npcName = Loc.IsChinese(lang) && !string.IsNullOrWhiteSpace(unit.ConcealedZhName)
                    ? unit.ConcealedZhName
                    : unit.DisplayName;
                npcName = EntityLabel.BaseName(npcName, unit.TemplateId, unit.DisplayName);
                return ColorMarkup.Wrap("npc", EntityLabel.Format(npcName, unit.TemplateId, 1, 1));
            }

            if (unit.IsMonster)
            {
                var id = string.IsNullOrEmpty(unit.TemplateId) ? "goblin" : unit.TemplateId;
                var display = Loc.MonsterName(lang, id);
                return ColorMarkup.Wrap("monster", EntityLabel.Format(display, id, 1, 1));
            }

            return EntityLabel.Player(string.IsNullOrEmpty(unit.OwnerPlayerName) ? unit.DisplayName : unit.OwnerPlayerName);
        }

        public static List<BattleUnit> LivingFoes(BattleState battle, BattleUnit attacker)
        {
            var foes = new List<BattleUnit>();
            foreach (var u in battle.Units)
            {
                if (u.Alive && u.Side != attacker.Side)
                {
                    foes.Add(u);
                }
            }

            return foes;
        }

        public static void AssignDefaultTargets(BattleState battle)
        {
            foreach (var unit in battle.Units)
            {
                var foes = LivingFoes(battle, unit);
                if (foes.Count > 0)
                {
                    unit.TargetId = foes[0].Id;
                }
            }
        }

        public static int FleeChance(BattleUnit unit)
        {
            var chance = 30 + unit.Spd * 5;
            if (chance < 25) chance = 25;
            if (chance > 80) chance = 80;
            return chance;
        }

        private static BattleState NewRoom()
        {
            return new BattleState
            {
                Width = DefaultWidth,
                Height = DefaultHeight,
                Blocked = new bool[DefaultWidth, DefaultHeight],
                Phase = BattlePhase.Fighting
            };
        }

        private static void PlaceParty(BattleState battle, IList<Character> party, BattleSide side, int teamIndex)
        {
            var glyphs = teamIndex == 0
                ? new[] { "A", "B", "C", "D" }
                : new[] { "W", "X", "Y", "Z" };

            for (var i = 0; i < party.Count && i < 4; i++)
            {
                var c = party[i];
                var unit = new BattleUnit
                {
                    Id = c.Name,
                    DisplayName = c.Name,
                    Glyph = glyphs[i],
                    Side = side,
                    OwnerPlayerName = c.Name,
                    Level = c.Level,
                    Power = c.Level,
                    X = teamIndex,
                    Y = i,
                    Hp = Math.Max(1, c.Hp),
                    MaxHp = c.MaxHp + c.GearHpBonus,
                    Atk = c.TotalAtk,
                    Def = c.TotalDef,
                    Spd = c.Spd,
                    MoveRange = c.MoveRange,
                    AttackRange = c.AttackRange,
                    IsMonster = false
                };
                CopyCharacterLoadout(unit, c);
                unit.Atk = EffectRuntime.EffectiveAtk(unit, c);
                unit.Def = EffectRuntime.EffectiveDef(unit, c);
                battle.Units.Add(unit);
                if (side == BattleSide.Party && !battle.PartyNames.Contains(c.Name))
                {
                    battle.PartyNames.Add(c.Name);
                }
            }
        }

        private static void PlaceMonsters(BattleState battle, IList<MonsterSpawn> monsters)
        {
            var glyphs = new[] { "1", "2", "3", "4" };
            for (var i = 0; i < monsters.Count && i < 4; i++)
            {
                var m = monsters[i];
                var unit = new BattleUnit
                {
                    Id = "m" + i + "-" + m.TemplateId,
                    DisplayName = m.Name,
                    TemplateId = m.TemplateId,
                    PlacementId = m.PlacementId,
                    Glyph = glyphs[i],
                    Side = BattleSide.Foe,
                    X = 1,
                    Y = i,
                    Hp = m.Hp,
                    MaxHp = m.MaxHp,
                    Atk = m.Atk,
                    Def = m.Def,
                    Spd = m.Spd,
                    MoveRange = m.MoveRange,
                    AttackRange = m.AttackRange,
                    IsMonster = true,
                    Level = m.Level > 0 ? m.Level : m.Depth,
                    Power = m.Level > 0 ? m.Level : m.Depth,
                    Modifiers = m.Modifiers ?? new List<AppliedModifier>(),
                    Statuses = m.Statuses ?? new List<ActiveStatus>(),
                    SpawnRollVersion = m.SpawnRollVersion
                };
                unit.Atk = EffectRuntime.EffectiveAtk(unit, null);
                unit.Def = EffectRuntime.EffectiveDef(unit, null);
                battle.Units.Add(unit);
            }
        }
    }
}
