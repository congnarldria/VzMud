using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Core
{
    public sealed partial class GameWorld
    {
        public const int DefaultCombatIntervalMs = GameConstants.DefaultCombatIntervalMs;
        public const int PotionCooldownMs = 3000;
        public const int FleeCooldownMs = 4000;
        public const int GearCooldownMs = 1500;

        private bool ShouldAggro(DungeonTile tile)
        {
            if (!AggroEnabled)
            {
                return false;
            }

            foreach (var monster in tile.Monsters)
            {
                if (monster.Aggressive)
                {
                    return true;
                }
            }

            return false;
        }

        private void StartMonsterBattle(CommandResult result, List<PlayerState> members, DungeonTile tile, MonsterSpawn? provoked = null)
        {
            var fighters = CollectRoomFighters(members);
            var chars = fighters.Select(m => m.Character).ToList();
            var battle = BattleEngine.CreatePartyVsMonsters(chars, tile.Monsters, tile.X, tile.Y, tile.Depth);
            if (fighters.Count > 0 && fighters[0].Character.Area == AreaKind.Town)
            {
                battle.TownLocation = fighters[0].Character.TownRoom;
            }

            if (provoked != null)
            {
                battle.ProvokedNpcPlacementId = provoked.PlacementId;
                NpcAttackedMood(provoked, true);
                foreach (var npcUnit in battle.Units.Where(u => u.IsMonster))
                {
                    npcUnit.ConcealedNpc = true;
                    npcUnit.ConcealedZhName = provoked.ZhName ?? "";
                }
            }

            BattleEngine.ArmHeartbeat(battle, _state.Clock.NowMs, CombatIntervalMs);
            _state.Battles[battle.Id] = battle;
            foreach (var m in fighters)
            {
                m.BattleId = battle.Id;
                result.Add(m.Name, Loc.T(Lang(m), "ok.encounter"));
                result.Add(m.Name, BattleEngine.Render(battle, Lang(m)));
            }
        }

        private List<PlayerState> CollectRoomFighters(List<PlayerState> seed)
        {
            var fighters = new List<PlayerState>();
            foreach (var member in seed)
            {
                if (member.Online && member.BattleId == null && !fighters.Contains(member))
                {
                    fighters.Add(member);
                }
            }

            if (fighters.Count == 0)
            {
                return fighters;
            }

            var anchor = fighters[0];
            foreach (var other in OnlinePlayers())
            {
                if (other.BattleId != null || fighters.Contains(other) || !SamePlace(other, anchor))
                {
                    continue;
                }

                var sameParty = anchor.PartyId != null && anchor.PartyId == other.PartyId;
                if (sameParty)
                {
                    fighters.Add(other);
                }
            }

            return fighters;
        }

        private void Challenge(CommandResult result, PlayerState player, string targetName)
        {
            if (player.BattleId != null)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.someoneFighting"));
                result.Ok = false;
                return;
            }

            if (player.Character.Area != AreaKind.Town || player.Character.TownRoom != TownRoom.Arena)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.needArena"));
                result.Ok = false;
                return;
            }

            if (string.IsNullOrWhiteSpace(targetName))
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.challengeWho"));
                result.Ok = false;
                return;
            }

            var match = TargetResolver.Resolve(OnlinePlayers(), TargetResolver.PlayerIds, targetName, Lang(player));
            if (!match.Success || match.Value == null)
            {
                result.Add(player.Name, match.Error);
                result.Ok = false;
                return;
            }

            var target = match.Value;
            if (target.Character.Area != AreaKind.Town || target.Character.TownRoom != TownRoom.Arena)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.targetNotArena"));
                result.Ok = false;
                return;
            }

            if (player.BattleId != null || target.BattleId != null)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.someoneFighting"));
                result.Ok = false;
                return;
            }

            if (player.PartyId != null && player.PartyId == target.PartyId)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.challengeAlly"));
                result.Ok = false;
                return;
            }

            var sideA = PartyMembers(player).Where(p => p.Online && SamePlace(p, player)).Select(p => p.Character).ToList();
            var sideB = PartyMembers(target).Where(p => p.Online && SamePlace(p, target)).Select(p => p.Character).ToList();
            var battle = BattleEngine.CreateArena(sideA, sideB);
            BattleEngine.ArmHeartbeat(battle, _state.Clock.NowMs, CombatIntervalMs);
            _state.Battles[battle.Id] = battle;
            foreach (var p in PartyMembers(player).Concat(PartyMembers(target)).Where(p => p.Online && (SamePlace(p, player) || SamePlace(p, target))).Distinct())
            {
                p.BattleId = battle.Id;
                result.Add(p.Name, Loc.F(Lang(p), "ok.arenaStart", player.Name, target.Name));
                result.Add(p.Name, BattleEngine.Render(battle, Lang(p)));
            }
        }

        private void EngageOrSwitch(CommandResult result, PlayerState player, string argument)
        {
            if (player.BattleId == null || !_state.Battles.ContainsKey(player.BattleId))
            {
                StartOrRefuseCombat(result, player, argument);
                return;
            }

            var battle = _state.Battles[player.BattleId];
            if (battle.Phase == BattlePhase.Ended)
            {
                FinishBattle(result, battle);
                return;
            }

            var unit = battle.FindUnit(player.Name);
            if (unit == null || !unit.Alive)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.downed"));
                result.Ok = false;
                return;
            }

            string error;
            var target = BattleEngine.FindTarget(battle, unit, argument, null, null, Lang(player), out error);
            if (target == null)
            {
                result.Add(player.Name, string.IsNullOrEmpty(error) ? Loc.T(Lang(player), "error.noTarget") : error);
                result.Ok = false;
                return;
            }

            unit.TargetId = target.Id;
            AssistParty(result, battle, player, target);
            BroadcastBattleLocalized(result, battle, "ok.engage", BattleEngine.Display(unit, "en"), BattleEngine.Display(target, "en"));
            foreach (var name in CombatViewers(battle))
            {
                var viewer = Find(name);
                result.Add(name, BattleEngine.Render(battle, viewer != null ? Lang(viewer) : "en"));
            }
        }

        private void AssistParty(CommandResult result, BattleState battle, PlayerState actor, BattleUnit target)
        {
            foreach (var other in OnlinePlayers())
            {
                if (string.Equals(other.Name, actor.Name, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (actor.PartyId == null || other.PartyId != actor.PartyId || !SamePlace(other, actor))
                {
                    continue;
                }

                if (other.BattleId == battle.Id)
                {
                    var ally = battle.FindUnit(other.Name);
                    if (ally != null && ally.Alive && string.IsNullOrEmpty(ally.TargetId))
                    {
                        ally.TargetId = target.Id;
                    }

                    continue;
                }

                if (other.BattleId != null)
                {
                    continue;
                }

                JoinBattle(battle, other);
                var unit = battle.FindUnit(other.Name);
                if (unit != null)
                {
                    unit.TargetId = target.Id;
                }

                result.Add(other.Name, Loc.T(Lang(other), "ok.assist"));
                result.Add(other.Name, BattleEngine.Render(battle, Lang(other)));
            }
        }

        private void JoinBattle(BattleState battle, PlayerState player)
        {
            if (battle.FindUnit(player.Name) != null)
            {
                player.BattleId = battle.Id;
                return;
            }

            var side = BattleSide.Party;
            if (battle.IsArena && battle.FoePlayerNames.Any(n => string.Equals(n, player.Name, StringComparison.OrdinalIgnoreCase)))
            {
                side = BattleSide.Foe;
            }

            var c = player.Character;
            battle.Units.Add(new BattleUnit
            {
                Id = c.Name,
                DisplayName = c.Name,
                Glyph = side == BattleSide.Party ? "A" : "W",
                Side = side,
                OwnerPlayerName = c.Name,
                Level = c.Level,
                Power = c.Level,
                Hp = Math.Max(1, c.Hp),
                MaxHp = c.MaxHp + c.GearHpBonus,
                Atk = c.TotalAtk,
                Def = c.TotalDef,
                Spd = c.Spd,
                MoveRange = c.MoveRange,
                AttackRange = c.AttackRange,
                NextAttackMs = _state.Clock.NowMs + CombatIntervalMs,
                IsMonster = false
            });
            var joined = battle.FindUnit(c.Name);
            if (joined != null)
            {
                BattleEngine.CopyCharacterLoadout(joined, c);
                joined.Atk = EffectRuntime.EffectiveAtk(joined, c);
                joined.Def = EffectRuntime.EffectiveDef(joined, c);
            }
            player.BattleId = battle.Id;
            if (side == BattleSide.Party && !battle.PartyNames.Contains(c.Name))
            {
                battle.PartyNames.Add(c.Name);
            }

            if (side == BattleSide.Foe && !battle.FoePlayerNames.Contains(c.Name))
            {
                battle.FoePlayerNames.Add(c.Name);
            }
        }

        private void TryFlee(CommandResult result, PlayerState player)
        {
            if (player.BattleId == null || !_state.Battles.ContainsKey(player.BattleId))
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.notInBattleShort"));
                result.Ok = false;
                return;
            }

            var battle = _state.Battles[player.BattleId];
            var unit = battle.FindUnit(player.Name);
            if (unit == null || !unit.Alive)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.downed"));
                result.Ok = false;
                return;
            }

            var now = _state.Clock.NowMs;
            if (now < unit.NextFleeMs)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.fleeWait"));
                result.Ok = false;
                return;
            }

            unit.NextFleeMs = now + FleeCooldownMs;
            var chance = BattleEngine.FleeChance(unit);
            if (_state.Rng.Next(100) >= chance)
            {
                BroadcastBattleLocalized(result, battle, "ok.fleeFail", player.Name);
                return;
            }

            battle.Units.Remove(unit);
            player.BattleId = null;
            player.Character.Hp = Math.Max(1, unit.Hp);
            RestoreGod(player);
            result.Add(player.Name, Loc.T(Lang(player), "ok.fleeOk"));
            BroadcastBattleLocalized(result, battle, "ok.fleeOther", player.Name);

            if (!battle.IsArena && player.Character.Area == AreaKind.Dungeon)
            {
                TryFleeStep(player);
            }
            else if (battle.IsArena)
            {
                player.Character.TownRoom = TownRoom.Square;
                SyncMapPosition(player);
                Reveal(player);
            }

            AppendLook(result, player);
            SettleAfterLeave(result, battle);
        }

        private void SettleAfterLeave(CommandResult result, BattleState battle)
        {
            RestoreBattleGods(battle);
            var partyLiving = battle.Units.Any(u => u.Alive && u.Side == BattleSide.Party);
            var foeLiving = battle.Units.Any(u => u.Alive && u.Side == BattleSide.Foe);
            var partyDead = battle.Units.Any(u => !u.Alive && u.Side == BattleSide.Party);
            if (partyLiving && foeLiving)
            {
                return;
            }

            if (!partyLiving && !partyDead)
            {
                if (battle.IsArena && foeLiving)
                {
                    battle.Phase = BattlePhase.Ended;
                    battle.WinnerSide = "foe";
                    FinishBattle(result, battle);
                    return;
                }

                DissolveBattle(result, battle);
                return;
            }

            BattleEngine.CheckEnd(battle);
            if (battle.Phase == BattlePhase.Ended)
            {
                FinishBattle(result, battle);
            }
        }

        private void TryFleeStep(PlayerState player)
        {
            var exits = Map.Exits(player.Character.X, player.Character.Y).ToList();
            if (exits.Count == 0)
            {
                return;
            }

            var dir = exits[_state.Rng.Next(exits.Count)];
            int dx, dy;
            Directions.Offset(dir, out dx, out dy);
            var nx = player.Character.X + dx;
            var ny = player.Character.Y + dy;
            if (!Map.Walkable(nx, ny))
            {
                return;
            }

            if (CountOnTile(nx, ny) >= DungeonMap.MaxOccupantsPerTile)
            {
                return;
            }

            player.Character.X = nx;
            player.Character.Y = ny;
            player.Character.Facing = dir;
            Reveal(player);
        }

        private void DissolveBattle(CommandResult result, BattleState battle)
        {
            foreach (var name in CombatViewers(battle))
            {
                var p = Find(name);
                if (p == null)
                {
                    continue;
                }

                p.BattleId = null;
                result.Add(name, Loc.T(Lang(p), "ok.combatEnded"));
            }

            _state.Battles.Remove(battle.Id);
        }

        /// <summary>Advance every active fight. The server calls this on a short poll; tests advance a manual clock.</summary>
        public CommandResult TickCombat()
        {
            lock (_state.Sync)
            {
                var result = new CommandResult();
                TickTileEffects(result);
                TickPassingThrough(result);
                TickAfkAndLinkDead(result);
                TickTownReturn(result);
                TickShutdown(result);
                TickSpatialRifts(result);
                TickCrowdReinforcement(result);
                TickWorldUnlocked(result);
                RestoreAllGods();
                TickCombatUnlocked(result);
                RestoreAllGods();
                return result;
            }
        }

        private void TickCombatUnlocked(CommandResult result)
        {
            var now = _state.Clock.NowMs;
            foreach (var battle in _state.Battles.Values.ToList())
            {
                if (battle.Phase == BattlePhase.Ended)
                {
                    FinishBattle(result, battle);
                    continue;
                }

                RestoreBattleGods(battle);
                foreach (var ticking in battle.Units)
                {
                    var hp = ticking.Hp;
                    EffectRuntime.TickStatuses(ticking.Statuses, now, ref hp, ticking.MaxHp);
                    if (hp < ticking.Hp)
                    {
                        RecordBattleDamage(result, battle, ticking.Hp - hp, ticking);
                    }
                    ticking.Hp = hp;
                    RestoreGodUnit(ticking);
                    if (ticking.OwnerPlayerName != null)
                    {
                        var owner = Find(ticking.OwnerPlayerName);
                        if (owner != null)
                        {
                            owner.Character.Hp = Math.Max(1, ticking.Hp);
                            owner.Character.Statuses = ticking.Statuses;
                        }
                    }
                }

                foreach (var unit in battle.Units.Where(u => u.Alive).ToList())
                {
                    if (now < unit.NextAttackMs)
                    {
                        continue;
                    }

                    var target = BattleEngine.ChooseTarget(battle, unit, _state.Rng, unit.IsMonster || IsAutoFighter(unit));
                    if (target == null)
                    {
                        unit.NextAttackMs = now + CombatIntervalMs;
                        continue;
                    }

                    BroadcastAttack(result, battle, unit, target);
                    unit.NextAttackMs = now + EffectRuntime.AttackIntervalMs(unit, CombatIntervalMs);
                    RestoreBattleGods(battle);
                    SyncCombatHp(battle);
                    BattleEngine.CheckEnd(battle);
                    if (battle.Phase == BattlePhase.Ended)
                    {
                        FinishBattle(result, battle);
                        break;
                    }
                }
            }
        }

        private bool IsAutoFighter(BattleUnit unit)
        {
            if (unit.OwnerPlayerName == null)
            {
                return false;
            }

            var player = Find(unit.OwnerPlayerName);
            return player != null && player.Character.Mode != ControlMode.Manual;
        }

        private void BroadcastAttack(CommandResult result, BattleState battle, BattleUnit attacker, BattleUnit defender)
        {
            var attackerPlayer = attacker.OwnerPlayerName != null ? Find(attacker.OwnerPlayerName) : null;
            var defenderPlayer = defender.OwnerPlayerName != null ? Find(defender.OwnerPlayerName) : null;
            attacker.Atk = EffectRuntime.EffectiveAtk(attacker, attackerPlayer != null ? attackerPlayer.Character : null);
            defender.Def = EffectRuntime.EffectiveDef(defender, defenderPlayer != null ? defenderPlayer.Character : null);
            if (attacker.ConcealedNpc && defenderPlayer != null)
            {
                // A provoked town NPC always strikes hard enough to tear space on its own.
                var threshold = TownRiftThreshold(Content.World?.SpatialRift ?? new SpatialRiftConfig());
                attacker.Atk = Math.Max(attacker.Atk, defender.Def + threshold / 2 + 1);
            }

            RestoreGodUnit(attacker);
            RestoreGodUnit(defender);

            var dodgeCtx = CombatSkillContext(battle, defender, defenderPlayer, attacker);
            var outmatched = OutmatchedRules.IsOutmatched(battle, attacker, defender);
            if (SkillEngine.RunTrigger(defender.Skills, "onHurt", dodgeCtx) > 0 && dodgeCtx.Dodged)
            {
                var dodgeDefenderHp = defender.Hp;
                var dodgeAttackerHp = attacker.Hp;
                ApplySkillContext(defender, defenderPlayer, dodgeCtx);
                attacker.Hp = Math.Max(0, dodgeCtx.TargetHp);
                RecordBattleDamage(result, battle,
                    Math.Max(0, dodgeDefenderHp - Math.Max(0, Math.Min(defender.MaxHp, dodgeCtx.Hp))) +
                    Math.Max(0, dodgeAttackerHp - attacker.Hp), defender);
                RestoreGodUnit(defender);
                RestoreGodUnit(attacker);
                foreach (var name in CombatViewers(battle))
                {
                    var viewer = Find(name);
                    result.Add(name, Loc.F(viewer != null ? Lang(viewer) : "en", "battle.dodge", BattleEngine.Display(defender, viewer != null ? Lang(viewer) : "en")));
                    if (!IgnoreCombatParticipant(name, attacker) && !IgnoreCombatParticipant(name, defender))
                        result.Messages[result.Messages.Count - 1].MarkFilterable(attacker.OwnerPlayerName ?? "");
                }

                return;
            }

            BattleHitNpcMood(attacker, defender);
            var before = defender.Hp;
            var defenderGod = IsGodUnit(defender);
            BattleEngine.ResolveAttack(battle, attacker, defender, "en", defenderGod, out var dealt);
            // Keep existing on-hit and critical-hit calculations for god players.
            var dmg = defenderGod ? Math.Min(Math.Max(0, before), dealt) : dealt;
            RecordBattleDamage(result, battle, dealt, attacker);

            var defenderBeforeExtra = defender.Hp;
            var attackerBeforeExtra = attacker.Hp;
            var extra = outmatched ? "" : EffectRuntime.ApplyOnHit(attacker, defender, attackerPlayer != null ? attackerPlayer.Character : null, ref dmg);
            RecordBattleDamage(result, battle, Math.Max(0, defenderBeforeExtra - defender.Hp), attacker);
            if (!ReferenceEquals(attacker, defender))
            {
                RecordBattleDamage(result, battle, Math.Max(0, attackerBeforeExtra - attacker.Hp), defender);
            }
            RestoreGodUnit(defender);
            RestoreGodUnit(attacker);

            var critBonus = 0;
            if (attackerPlayer != null && attackerPlayer.Character.Weapon != null)
            {
                critBonus = (int)Math.Round(AffinityCatalogLive.Current.Resolve(attackerPlayer.Character, attackerPlayer.Character.Weapon).CritBonus);
            }

            var crit = _state.Rng.Next(100) < 8 + (attackerPlayer != null ? attackerPlayer.Character.Luk / 4 : 0) + critBonus;
            if (outmatched) crit = false;
            var shownDamage = defenderGod ? dealt : dmg;
            if (crit && defender.Alive)
            {
                var bonus = Math.Max(1, dmg / 2);
                var defenderBeforeCrit = defender.Hp;
                defender.Hp = Math.Max(0, defender.Hp - bonus);
                dmg += bonus;
                shownDamage = defenderGod ? (int)Math.Min(int.MaxValue, (long)dealt + bonus) : dmg;
                RecordBattleDamage(result, battle, defenderGod ? bonus : Math.Max(0, defenderBeforeCrit - defender.Hp), attacker);
                RestoreGodUnit(defender);
            }

            PulseCombatSkills(result, battle, attacker, attackerPlayer, defender, "onHit");
            PulseCombatSkills(result, battle, defender, defenderPlayer, attacker, "onHurt");
            if (crit)
            {
                PulseCombatSkills(result, battle, attacker, attackerPlayer, defender, "onCrit");
            }

            RestoreBattleGods(battle);
            if (!defender.Alive)
            {
                PulseCombatSkills(result, battle, attacker, attackerPlayer, defender, "onKill");
            }

            RestoreBattleGods(battle);
            BattleEngine.CheckEnd(battle);
            foreach (var name in CombatViewers(battle))
            {
                var viewer = Find(name);
                var lang = viewer != null ? Lang(viewer) : "en";
                var text = outmatched
                    ? OutmatchedMessage(lang, viewer, attacker, defender)
                    : Loc.F(lang, "battle.hit", BattleEngine.Display(attacker, lang), BattleEngine.Display(defender, lang), shownDamage);
                if (!string.IsNullOrWhiteSpace(extra))
                {
                    text += extra;
                }

                if (crit)
                {
                    text += Loc.T(lang, "battle.crit");
                }

                if (!defender.Alive)
                {
                    text += Loc.F(lang, "battle.kill", BattleEngine.Display(defender, lang));
                }
                else if (!defender.ConcealedNpc)
                {
                    text += Loc.F(lang, "battle.hp", BattleEngine.Display(defender, lang), defender.Hp, defender.MaxHp);
                }

                result.Add(name, text);
                // Participants, deaths, and outmatched warnings always receive the full message.
                if (!IgnoreCombatParticipant(name, attacker) && !IgnoreCombatParticipant(name, defender) &&
                    defender.Alive && !outmatched)
                    result.Messages[result.Messages.Count - 1].MarkFilterable(attacker.OwnerPlayerName ?? "");
            }
        }

        private void PulseCombatSkills(CommandResult result, BattleState battle, BattleUnit unit, PlayerState? player, BattleUnit other, string trigger)
        {
            var ctx = CombatSkillContext(battle, unit, player, other);
            if (SkillEngine.RunTrigger(unit.Skills, trigger, ctx) <= 0)
            {
                return;
            }

            var unitBefore = unit.Hp;
            ApplySkillContext(unit, player, ctx);
            var damage = Math.Max(0, unitBefore - Math.Max(0, Math.Min(unit.MaxHp, ctx.Hp)));
            if (other != null)
            {
                var otherBefore = other.Hp;
                other.Hp = Math.Max(0, ctx.TargetHp);
                damage += Math.Max(0, otherBefore - other.Hp);
            }

            RecordBattleDamage(result, battle, damage, unit);
            RestoreGodUnit(unit);
            RestoreGodUnit(other);
            if (player != null && !string.IsNullOrWhiteSpace(ctx.Log.ToString()))
            {
                result.Add(player.Name, Loc.F(Lang(player), "ok.skill", ctx.Log.ToString().Trim()));
            }
        }

        private SkillContext SkillContextFor(BattleUnit unit, PlayerState? player, BattleUnit other)
        {
            return new SkillContext
            {
                Rng = _state.Rng,
                NowMs = _state.Clock.NowMs,
                Hp = unit.Hp,
                MaxHp = unit.MaxHp,
                TargetHp = other != null ? other.Hp : 0,
                Mana = player != null ? player.Character.Mana : 0,
                Gold = player != null ? player.Character.Gold : 0,
                Xp = player != null ? player.Character.Exp : 0,
                Statuses = unit.Statuses ?? new List<ActiveStatus>()
            };
        }

        private void ApplySkillContext(BattleUnit unit, PlayerState? player, SkillContext ctx)
        {
            unit.Hp = Math.Max(0, Math.Min(unit.MaxHp, ctx.Hp));
            if (ctx.TargetHp >= 0)
            {
                // Target HP is applied by the caller when needed.
            }

            unit.Statuses = ctx.Statuses;
            if (player != null)
            {
                player.Character.Hp = Math.Max(1, unit.Hp);
                player.Character.Mana = Math.Max(0, ctx.Mana);
                player.Character.Gold = Math.Max(0, ctx.Gold);
                player.Character.Exp = Math.Max(0, ctx.Xp);
                player.Character.Statuses = ctx.Statuses;
            }

            RestoreGodUnit(unit);
        }

        private void FinishBattle(CommandResult result, BattleState battle)
        {
            RestoreBattleGods(battle);
            var gods = battle.Units.Where(IsGodUnit).ToList();
            if (gods.Count > 0)
            {
                var partyAlive = battle.Units.Any(u => u.Alive && u.Side == BattleSide.Party);
                var foeAlive = battle.Units.Any(u => u.Alive && u.Side == BattleSide.Foe);
                if (partyAlive && foeAlive)
                {
                    // A god player cannot lose while their side is still alive.
                    battle.Phase = BattlePhase.Fighting;
                    battle.WinnerSide = null;
                    return;
                }

                if (partyAlive && gods.Any(u => u.Side == BattleSide.Party))
                {
                    battle.WinnerSide = "party";
                }
                else if (foeAlive && gods.Any(u => u.Side == BattleSide.Foe))
                {
                    battle.WinnerSide = "foe";
                }
            }

            var partyWon = battle.WinnerSide == "party";
            var fledOrGone = battle.WinnerSide == null;
            foreach (var unit in battle.Units.Where(u => !u.IsMonster && u.OwnerPlayerName != null))
            {
                var p = Find(unit.OwnerPlayerName!);
                if (p == null)
                {
                    continue;
                }

                p.Character.Hp = Math.Max(1, unit.Hp);
                p.BattleId = null;
            }

            foreach (var name in CombatViewers(battle))
            {
                var p = Find(name);
                if (p != null)
                {
                    p.BattleId = null;
                }
            }

            if (fledOrGone)
            {
                _state.Battles.Remove(battle.Id);
                return;
            }

            if (battle.IsArena)
            {
                var key = partyWon ? "ok.arenaWinA" : "ok.arenaWinB";
                foreach (var name in battle.PartyNames.Concat(battle.FoePlayerNames).Distinct())
                {
                    var p = Find(name);
                    if (p == null) continue;
                    p.Character.Hp = p.Character.MaxHp;
                    p.BattleId = null;
                    result.Add(name, Loc.T(Lang(p), key));
                    AppendLook(result, p);
                }
            }
            else
            {
                var tile = battle.TownLocation.HasValue
                    ? TownState(battle.TownLocation.Value).Tile
                    : Map[battle.TileX, battle.TileY];
                if (partyWon)
                {
                    List<MonsterSpawn> fallen;
                    if (!string.IsNullOrEmpty(battle.ProvokedNpcPlacementId))
                    {
                        fallen = FinishNpcVictory(battle);
                    }
                    else
                    {
                        fallen = tile.Monsters.ToList();
                        tile.Monsters.Clear();
                    }
                    if (battle.TownLocation.HasValue)
                    {
                        LeaveTownLoot(battle.TownLocation.Value, fallen, battle.Depth);
                    }
                    else
                    {
                        LeaveCorpsesUnlocked(tile, fallen);
                    }
                    foreach (var name in battle.PartyNames)
                    {
                        var p = Find(name);
                        if (p == null) continue;
                        GrantExp(result, p, 8 + battle.Depth * 2);
                        result.Add(name, Loc.T(Lang(p), "ok.victory"));
                        AppendLook(result, p);
                    }
                }
                else
                {
                    foreach (var name in battle.PartyNames)
                    {
                        var p = Find(name);
                        if (p == null) continue;
                        if (IsGod(p))
                        {
                            RestoreGod(p);
                            continue;
                        }
                        p.Character.Area = AreaKind.Town;
                        p.Character.TownRoom = TownRoom.Tavern;
                        SyncMapPosition(p);
                        Reveal(p);
                        ApplyDeath(result, p);
                        result.Add(name, Loc.T(Lang(p), "ok.defeat"));
                        AppendLook(result, p);
                    }
                }
            }

            _state.Battles.Remove(battle.Id);
        }

        private void ForfeitBattle(CommandResult result, PlayerState player)
        {
            if (player.BattleId == null || !_state.Battles.ContainsKey(player.BattleId))
            {
                player.BattleId = null;
                return;
            }

            var battle = _state.Battles[player.BattleId];
            var unit = battle.FindUnit(player.Name);
            if (IsGod(player))
            {
                // Leaving a battle must not kill or penalize a god player.
                if (unit != null)
                {
                    battle.Units.Remove(unit);
                }
                battle.PartyNames.RemoveAll(n => string.Equals(n, player.Name, StringComparison.OrdinalIgnoreCase));
                battle.FoePlayerNames.RemoveAll(n => string.Equals(n, player.Name, StringComparison.OrdinalIgnoreCase));
                player.BattleId = null;
                RestoreGod(player);
                BroadcastBattle(result, battle, Loc.F("en", "ok.forfeit", player.Name));

                var partyAlive = battle.Units.Any(u => u.Alive && u.Side == BattleSide.Party);
                var foeAlive = battle.Units.Any(u => u.Alive && u.Side == BattleSide.Foe);
                if (partyAlive && foeAlive)
                {
                    return;
                }

                if (!partyAlive && !battle.Units.Any(u => u.Side == BattleSide.Party && !u.Alive) &&
                    battle.PartyNames.Count == 0)
                {
                    DissolveBattle(result, battle);
                    return;
                }

                BattleEngine.CheckEnd(battle);
                if (battle.Phase == BattlePhase.Ended)
                {
                    FinishBattle(result, battle);
                }
                return;
            }

            if (unit != null)
            {
                unit.Hp = 0;
            }

            player.BattleId = null;
            player.Character.Hp = 1;
            BattleEngine.CheckEnd(battle);
            BroadcastBattle(result, battle, Loc.F("en", "ok.forfeit", player.Name));
            if (battle.Phase == BattlePhase.Ended)
            {
                FinishBattle(result, battle);
            }
        }

        private void GrantExp(CommandResult result, PlayerState player, int exp)
        {
            player.Character.Exp += exp;
            result.Add(player.Name, Loc.F(Lang(player), "ok.exp", exp));
            var cap = Math.Max(1, ClassCatalogLive.Current.LevelCap);
            while (player.Character.Level < cap && player.Character.Exp >= player.Character.ExpToNext())
            {
                player.Character.Exp -= player.Character.ExpToNext();
                player.Character.Level++;
                ApplyLevelGrowth(result, player);
            }

            if (player.Character.Level >= cap)
            {
                player.Character.Exp = 0;
            }
        }

        private void BroadcastBattle(CommandResult result, BattleState battle, string text)
        {
            foreach (var name in CombatViewers(battle))
            {
                result.Add(name, text);
            }
        }

        private void BroadcastBattleLocalized(CommandResult result, BattleState battle, string key, params object[] args)
        {
            foreach (var name in CombatViewers(battle))
            {
                var viewer = Find(name);
                result.Add(name, Loc.F(viewer != null ? Lang(viewer) : "en", key, args));
            }
        }

        private List<string> CombatViewers(BattleState battle)
        {
            var names = new List<string>();
            foreach (var name in battle.PartyNames.Concat(battle.FoePlayerNames))
            {
                if (!names.Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)))
                {
                    names.Add(name);
                }
            }

            foreach (var unit in battle.Units)
            {
                if (unit.OwnerPlayerName != null &&
                    !names.Any(n => string.Equals(n, unit.OwnerPlayerName, StringComparison.OrdinalIgnoreCase)))
                {
                    names.Add(unit.OwnerPlayerName);
                }
            }

            return names;
        }

        private void SyncBattleHp(PlayerState player)
        {
            if (player.BattleId == null || !_state.Battles.ContainsKey(player.BattleId))
            {
                return;
            }

            var unit = _state.Battles[player.BattleId].FindUnit(player.Name);
            if (unit != null)
            {
                if (IsGodUnit(unit))
                {
                    RestoreGodUnit(unit);
                    return;
                }

                player.Character.Hp = Math.Max(0, unit.Hp);
                if (player.Character.Hp < 1 && unit.Alive)
                {
                    player.Character.Hp = 1;
                }
            }
        }

        private void SyncCombatHp(BattleState battle)
        {
            foreach (var unit in battle.Units.Where(u => u.OwnerPlayerName != null))
            {
                var p = Find(unit.OwnerPlayerName!);
                if (p != null)
                {
                    if (IsGodUnit(unit))
                    {
                        RestoreGodUnit(unit);
                    }
                    else
                    {
                        p.Character.Hp = Math.Max(0, unit.Hp);
                    }
                }
            }
        }

        private void SyncBattleGear(PlayerState player)
        {
            if (player.BattleId == null || !_state.Battles.ContainsKey(player.BattleId))
            {
                return;
            }

            var unit = _state.Battles[player.BattleId].FindUnit(player.Name);
            if (unit == null)
            {
                return;
            }

            BattleEngine.CopyCharacterLoadout(unit, player.Character);
            unit.Atk = EffectRuntime.EffectiveAtk(unit, player.Character);
            unit.Def = EffectRuntime.EffectiveDef(unit, player.Character);
            unit.MaxHp = player.Character.MaxHp + player.Character.GearHpBonus;
        }

        private bool RefuseIfFightingMove(CommandResult result, PlayerState player)
        {
            if (player.BattleId == null)
            {
                return false;
            }

            result.Add(player.Name, Loc.T(Lang(player), "error.battleMoveHint"));
            result.Ok = false;
            return true;
        }

        private bool TryCombatCooldown(CommandResult result, PlayerState player, bool item)
        {
            if (player.BattleId == null || !_state.Battles.ContainsKey(player.BattleId))
            {
                return true;
            }

            var unit = _state.Battles[player.BattleId].FindUnit(player.Name);
            if (unit == null)
            {
                return true;
            }

            var now = _state.Clock.NowMs;
            if (item)
            {
                if (now < unit.NextItemMs)
                {
                    result.Add(player.Name, Loc.T(Lang(player), "error.itemWait"));
                    result.Ok = false;
                    return false;
                }

                unit.NextItemMs = now + PotionCooldownMs;
                return true;
            }

            if (now < unit.NextGearMs)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.gearWait"));
                result.Ok = false;
                return false;
            }

            unit.NextGearMs = now + GearCooldownMs;
            return true;
        }
    }
}
