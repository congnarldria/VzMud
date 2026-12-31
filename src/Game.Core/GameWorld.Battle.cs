using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Core
{
    public sealed partial class GameWorld
    {
        private void StartMonsterBattle(CommandResult result, List<PlayerState> members, DungeonTile tile)
        {
            var chars = members.Select(m => m.Character).ToList();
            var battle = BattleEngine.CreatePartyVsMonsters(chars, tile.Monsters, tile.X, tile.Y, tile.Depth);
            _battles[battle.Id] = battle;
            foreach (var m in members)
            {
                m.BattleId = battle.Id;
                result.Add(m.Name, Loc.T(Lang(m), "ok.encounter"));
                result.Add(m.Name, BattleEngine.Render(battle, Lang(m)));
            }
        }

        private void Challenge(CommandResult result, PlayerState player, string targetName)
        {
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

            var sideA = PartyMembers(player).Where(p => p.Online).Select(p => p.Character).ToList();
            var sideB = PartyMembers(target).Where(p => p.Online).Select(p => p.Character).ToList();
            var battle = BattleEngine.CreateArena(sideA, sideB);
            _battles[battle.Id] = battle;
            foreach (var p in PartyMembers(player).Concat(PartyMembers(target)).Where(p => p.Online).Distinct())
            {
                p.BattleId = battle.Id;
                result.Add(p.Name, Loc.F(Lang(p), "ok.arenaStart", player.Name, target.Name));
                result.Add(p.Name, BattleEngine.Render(battle, Lang(p)));
            }
        }

        private void HandleBattleCommand(CommandResult result, PlayerState player, ActionCommand command)
        {
            var battle = _battles[player.BattleId!];
            if (command.Type == ActionType.Look || command.Type == ActionType.Map)
            {
                if (command.Type == ActionType.Look && !string.IsNullOrWhiteSpace(command.Argument))
                {
                    HandleLook(result, player, command.Argument);
                    return;
                }

                result.Add(player.Name, BattleEngine.Render(battle, Lang(player)));
                return;
            }

            if (command.Type == ActionType.Help)
            {
                result.Add(player.Name, TextRenderer.Help(Lang(player), command.Argument));
                return;
            }

            if (command.Type == ActionType.Status || command.Type == ActionType.Score)
            {
                result.Add(player.Name, TextRenderer.Status(player.Character, player.Character.Mode, Lang(player)));
                return;
            }

            if (command.Type == ActionType.Hp)
            {
                result.Add(player.Name, Loc.F(Lang(player), "ok.hp", player.Character.Hp, player.Character.MaxHp));
                return;
            }

            if (command.Type == ActionType.Inventory)
            {
                result.Add(player.Name, TextRenderer.Inventory(player.Character, Lang(player)));
                return;
            }

            if (command.Type == ActionType.Say)
            {
                HandleSay(result, player, command.Argument);
                return;
            }

            if (command.Type == ActionType.Tell)
            {
                Tell(result, player, command.Argument);
                return;
            }

            if (command.Type == ActionType.Reply)
            {
                Reply(result, player, command.Argument);
                return;
            }

            if (command.Type == ActionType.Chat)
            {
                Chat(result, player, command.Argument);
                return;
            }

            if (command.Type == ActionType.Emote)
            {
                Emote(result, player, command.Argument);
                return;
            }

            if (command.Type == ActionType.Who)
            {
                result.Add(player.Name, Loc.F(Lang(player), "ok.who", string.Join(", ", OnlineNamesUnlocked())));
                return;
            }

            if (command.Type == ActionType.Alias)
            {
                HandleAlias(result, player, command.Argument);
                return;
            }

            if (command.Type == ActionType.History)
            {
                ShowHistory(result, player);
                return;
            }

            if (command.Type == ActionType.SetLang)
            {
                SetLang(result, player, command.Argument);
                return;
            }

            if (command.Type == ActionType.Quit)
            {
                result.Add(player.Name, Loc.T(Lang(player), "ok.battleQuit"));
                result.Disconnect = true;
                return;
            }

            if (command.Type == ActionType.SetAuto || command.Type == ActionType.SetManual || command.Type == ActionType.SetAi)
            {
                DispatchNonBattle(result, player, command);
                return;
            }

            if (command.Type == ActionType.UseItem)
            {
                UseItem(result, player, command.Argument);
                return;
            }

            if (battle.Phase == BattlePhase.Ended)
            {
                FinishBattle(result, battle);
                return;
            }

            if (!IsActorsPhase(battle, player))
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.notYourPhase"));
                result.Ok = false;
                return;
            }

            var unit = battle.FindUnit(player.Name);
            if (unit == null || !unit.Alive)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.downed"));
                result.Ok = false;
                return;
            }

            string message;
            if (command.Type == ActionType.BattleWait)
            {
                BattleEngine.Wait(unit);
                message = Loc.F(Lang(player), "ok.wait", unit.DisplayName);
            }
            else if (command.Type == ActionType.BattleMove || command.Type == ActionType.MoveCompass ||
                     command.Type == ActionType.Go ||
                     command.Type == ActionType.Forward || command.Type == ActionType.Back)
            {
                if (command.TargetX.HasValue && command.TargetY.HasValue)
                {
                    message = BattleEngine.TryMove(battle, unit, command.TargetX.Value, command.TargetY.Value, Lang(player));
                }
                else if (command.Type == ActionType.Go && (command.Dx != 0 || command.Dy != 0))
                {
                    message = BattleEngine.TryMoveDelta(battle, unit, command.Dx, command.Dy, Lang(player));
                }
                else
                {
                    var dir = command.Compass ?? (command.Type == ActionType.Back
                        ? Directions.Opposite(player.Character.Facing)
                        : player.Character.Facing);
                    if (command.Type == ActionType.MoveCompass && command.Compass.HasValue)
                    {
                        dir = command.Compass.Value;
                    }

                    message = BattleEngine.TryMoveStep(battle, unit, dir, Lang(player));
                }
            }
            else if (command.Type == ActionType.Attack)
            {
                string error;
                var target = BattleEngine.FindTarget(battle, unit, command.Argument, command.TargetX, command.TargetY, Lang(player), out error);
                if (target == null)
                {
                    result.Add(player.Name, string.IsNullOrEmpty(error) ? Loc.T(Lang(player), "error.noTarget") : error);
                    result.Ok = false;
                    return;
                }

                message = BattleEngine.TryAttack(battle, unit, target, Lang(player));
            }
            else
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.battleCommand"));
                result.Ok = false;
                return;
            }

            BroadcastBattle(result, battle, message);
            foreach (var name in battle.PartyNames.Concat(battle.FoePlayerNames).Distinct())
            {
                var viewer = Find(name);
                result.Add(name, BattleEngine.Render(battle, viewer != null ? Lang(viewer) : "en"));
            }

            AfterPlayerAction(result, battle);
        }

        private void DispatchNonBattle(CommandResult result, PlayerState player, ActionCommand command)
        {
            var battleId = player.BattleId;
            player.BattleId = null;
            Dispatch(result, player, command);
            player.BattleId = battleId;
        }

        private void AfterPlayerAction(CommandResult result, BattleState battle)
        {
            BattleEngine.CheckEnd(battle);
            if (battle.Phase == BattlePhase.Ended)
            {
                FinishBattle(result, battle);
                return;
            }

            var actingSide = battle.Phase == BattlePhase.Player ? BattleSide.Party : BattleSide.Foe;
            if (!BattleEngine.AllSideActed(battle, actingSide))
            {
                return;
            }

            if (!battle.IsArena && battle.Phase == BattlePhase.Player)
            {
                RunMonsterPhase(result, battle);
                BattleEngine.CheckEnd(battle);
                if (battle.Phase == BattlePhase.Ended)
                {
                    FinishBattle(result, battle);
                    return;
                }

                battle.TurnNumber++;
                BattleEngine.BeginPhase(battle, BattlePhase.Player);
                foreach (var name in battle.PartyNames)
                {
                    var viewer = Find(name);
                    var lang = viewer != null ? Lang(viewer) : "en";
                    result.Add(name, Loc.F(lang, "ok.phasePlayer", battle.TurnNumber));
                    result.Add(name, BattleEngine.Render(battle, lang));
                }

                return;
            }

            if (battle.IsArena)
            {
                if (battle.Phase == BattlePhase.Player)
                {
                    BattleEngine.BeginPhase(battle, BattlePhase.Enemy);
                    BroadcastBattleKey(result, battle, "ok.phaseFoePlayers");
                }
                else
                {
                    battle.TurnNumber++;
                    BattleEngine.BeginPhase(battle, BattlePhase.Player);
                    foreach (var name in battle.PartyNames.Concat(battle.FoePlayerNames).Distinct())
                    {
                        var viewer = Find(name);
                        result.Add(name, Loc.F(viewer != null ? Lang(viewer) : "en", "ok.phaseRound", battle.TurnNumber));
                    }
                }

                foreach (var name in battle.PartyNames.Concat(battle.FoePlayerNames).Distinct())
                {
                    var viewer = Find(name);
                    result.Add(name, BattleEngine.Render(battle, viewer != null ? Lang(viewer) : "en"));
                }
            }
        }

        private void RunMonsterPhase(CommandResult result, BattleState battle)
        {
            BroadcastBattleKey(result, battle, "ok.phaseEnemy");
            BattleEngine.BeginPhase(battle, BattlePhase.Enemy);
            foreach (var monster in battle.Units.Where(u => u.Alive && u.IsMonster).ToList())
            {
                var ctx = new DecisionContext
                {
                    PlayerName = monster.Id,
                    InBattle = true,
                    Battle = battle,
                    BattleUnitId = monster.Id,
                    Hp = monster.Hp,
                    MaxHp = monster.MaxHp
                };
                ctx.HasPotion = false;
                var guard = 0;
                while (!monster.HasActed && monster.Alive && guard++ < 4)
                {
                    var cmd = _localAuto.Decide(ctx);
                    if (cmd.Type == ActionType.BattleMove && cmd.TargetX.HasValue && cmd.TargetY.HasValue)
                    {
                        BroadcastBattle(result, battle, BattleEngine.TryMove(battle, monster, cmd.TargetX.Value, cmd.TargetY.Value, "en"));
                    }
                    else if (cmd.Type == ActionType.Attack)
                    {
                        var target = BattleEngine.FindTarget(battle, monster, cmd.Argument, cmd.TargetX, cmd.TargetY);
                        if (target != null)
                        {
                            BroadcastBattle(result, battle, BattleEngine.TryAttack(battle, monster, target, "en"));
                        }
                        else
                        {
                            BattleEngine.Wait(monster);
                        }
                    }
                    else
                    {
                        BattleEngine.Wait(monster);
                    }

                    ctx.Battle = battle;
                }

                BattleEngine.CheckEnd(battle);
                if (battle.Phase == BattlePhase.Ended)
                {
                    return;
                }
            }
        }

        private void FinishBattle(CommandResult result, BattleState battle)
        {
            var partyWon = battle.WinnerSide == "party";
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

            if (battle.IsArena)
            {
                var key = partyWon ? "ok.arenaWinA" : "ok.arenaWinB";
                foreach (var name in battle.PartyNames.Concat(battle.FoePlayerNames))
                {
                    var p = Find(name);
                    if (p == null) continue;
                    p.Character.Hp = p.Character.MaxHp;
                    result.Add(name, Loc.T(Lang(p), key));
                    AppendLook(result, p);
                }
            }
            else
            {
                var tile = Map[battle.TileX, battle.TileY];
                if (partyWon)
                {
                    tile.Monsters.Clear();
                    var gold = 6 + _rng.Next(8) + battle.Depth * 2;
                    tile.GroundGold += gold;
                    tile.GroundItems.Add(LootGenerator.RollDrop(_rng, battle.Depth));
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
                        p.Character.Area = AreaKind.Town;
                        p.Character.TownRoom = TownRoom.Tavern;
                        p.Character.Hp = Math.Max(1, p.Character.MaxHp / 2);
                        result.Add(name, Loc.T(Lang(p), "ok.defeat"));
                        AppendLook(result, p);
                    }
                }
            }

            _battles.Remove(battle.Id);
        }

        private void ForfeitBattle(CommandResult result, PlayerState player)
        {
            if (player.BattleId == null || !_battles.ContainsKey(player.BattleId))
            {
                player.BattleId = null;
                return;
            }

            var battle = _battles[player.BattleId];
            var unit = battle.FindUnit(player.Name);
            if (unit != null)
            {
                unit.Hp = 0;
                unit.HasActed = true;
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
            while (player.Character.Exp >= player.Character.ExpToNext())
            {
                player.Character.Exp -= player.Character.ExpToNext();
                player.Character.Level++;
                player.Character.MaxHp += 4;
                player.Character.Hp = player.Character.MaxHp;
                player.Character.BaseAtk += 1;
                player.Character.BaseDef += 1;
                result.Add(player.Name, Loc.F(Lang(player), "ok.level", player.Character.Level));
            }
        }

        private bool IsActorsPhase(BattleState battle, PlayerState player)
        {
            var unit = battle.FindUnit(player.Name);
            if (unit == null)
            {
                return false;
            }

            if (battle.Phase == BattlePhase.Player)
            {
                return unit.Side == BattleSide.Party;
            }

            if (battle.Phase == BattlePhase.Enemy && battle.IsArena)
            {
                return unit.Side == BattleSide.Foe;
            }

            return false;
        }

        private void BroadcastBattle(CommandResult result, BattleState battle, string text)
        {
            foreach (var name in battle.PartyNames.Concat(battle.FoePlayerNames).Distinct())
            {
                result.Add(name, text);
            }

            if (!battle.IsArena)
            {
                foreach (var unit in battle.Units.Where(u => u.OwnerPlayerName != null))
                {
                    if (!battle.PartyNames.Contains(unit.OwnerPlayerName!))
                    {
                        result.Add(unit.OwnerPlayerName!, text);
                    }
                }
            }
        }

        private void BroadcastBattleKey(CommandResult result, BattleState battle, string key)
        {
            foreach (var name in battle.PartyNames.Concat(battle.FoePlayerNames).Distinct())
            {
                var viewer = Find(name);
                result.Add(name, Loc.T(viewer != null ? Lang(viewer) : "en", key));
            }
        }

        private void SyncBattleHp(PlayerState player)
        {
            if (player.BattleId == null || !_battles.ContainsKey(player.BattleId))
            {
                return;
            }

            var unit = _battles[player.BattleId].FindUnit(player.Name);
            if (unit != null)
            {
                player.Character.Hp = Math.Max(1, unit.Hp);
            }
        }
    }
}
