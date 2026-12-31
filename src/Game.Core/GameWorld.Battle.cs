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
                result.Add(m.Name, "遭遇戰開始！怪物擋住去路。");
                result.Add(m.Name, BattleEngine.Render(battle));
            }
        }

        private void Challenge(CommandResult result, PlayerState player, string targetName)
        {
            if (player.Character.Area != AreaKind.Town || player.Character.TownRoom != TownRoom.Arena)
            {
                result.Add(player.Name, "請先到競技場再挑戰。");
                result.Ok = false;
                return;
            }

            if (string.IsNullOrWhiteSpace(targetName))
            {
                result.Add(player.Name, "挑戰誰？");
                result.Ok = false;
                return;
            }

            var target = Find(targetName.Trim());
            if (target == null || !target.Online)
            {
                result.Add(player.Name, "對方不在線上。");
                result.Ok = false;
                return;
            }

            if (target.Character.Area != AreaKind.Town || target.Character.TownRoom != TownRoom.Arena)
            {
                result.Add(player.Name, "對方不在競技場。");
                result.Ok = false;
                return;
            }

            if (player.BattleId != null || target.BattleId != null)
            {
                result.Add(player.Name, "有人正在戰鬥中。");
                result.Ok = false;
                return;
            }

            if (player.PartyId != null && player.PartyId == target.PartyId)
            {
                result.Add(player.Name, "不能挑戰自己的隊友。");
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
                result.Add(p.Name, "競技場開戰！" + player.Name + " 對上 " + target.Name + "。");
                result.Add(p.Name, BattleEngine.Render(battle));
            }
        }

        private void HandleBattleCommand(CommandResult result, PlayerState player, ActionCommand command)
        {
            var battle = _battles[player.BattleId!];
            if (command.Type == ActionType.Look || command.Type == ActionType.Map)
            {
                result.Add(player.Name, BattleEngine.Render(battle));
                return;
            }

            if (command.Type == ActionType.Help)
            {
                result.Add(player.Name, TextRenderer.Help());
                return;
            }

            if (command.Type == ActionType.Status)
            {
                result.Add(player.Name, TextRenderer.Status(player.Character, player.Character.Mode));
                return;
            }

            if (command.Type == ActionType.Inventory)
            {
                result.Add(player.Name, TextRenderer.Inventory(player.Character));
                return;
            }

            if (command.Type == ActionType.Say)
            {
                HandleSay(result, player, command.Argument);
                return;
            }

            if (command.Type == ActionType.Quit)
            {
                result.Add(player.Name, "戰鬥中離線將視為倒下。");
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
                result.Add(player.Name, "現在不是你的行動階段。");
                result.Ok = false;
                return;
            }

            var unit = battle.FindUnit(player.Name);
            if (unit == null || !unit.Alive)
            {
                result.Add(player.Name, "你已倒下，等待戰鬥結束。");
                result.Ok = false;
                return;
            }

            string message;
            if (command.Type == ActionType.BattleWait)
            {
                BattleEngine.Wait(unit);
                message = unit.DisplayName + " 待機。";
            }
            else if (command.Type == ActionType.BattleMove || command.Type == ActionType.MoveCompass ||
                     command.Type == ActionType.Forward || command.Type == ActionType.Back)
            {
                if (command.TargetX.HasValue && command.TargetY.HasValue)
                {
                    message = BattleEngine.TryMove(battle, unit, command.TargetX.Value, command.TargetY.Value);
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

                    message = BattleEngine.TryMoveStep(battle, unit, dir);
                }
            }
            else if (command.Type == ActionType.Attack)
            {
                var target = BattleEngine.FindTarget(battle, unit, command.Argument, command.TargetX, command.TargetY);
                if (target == null)
                {
                    result.Add(player.Name, "射程內沒有可攻擊的目標。先移動靠近。");
                    result.Ok = false;
                    return;
                }

                message = BattleEngine.TryAttack(battle, unit, target);
            }
            else
            {
                result.Add(player.Name, "戰鬥中無法執行這個指令。");
                result.Ok = false;
                return;
            }

            BroadcastBattle(result, battle, message);
            BroadcastBattle(result, battle, BattleEngine.Render(battle));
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
                BroadcastBattle(result, battle, "—— 我方回合 " + battle.TurnNumber + " ——");
                BroadcastBattle(result, battle, BattleEngine.Render(battle));
                return;
            }

            if (battle.IsArena)
            {
                if (battle.Phase == BattlePhase.Player)
                {
                    BattleEngine.BeginPhase(battle, BattlePhase.Enemy);
                    BroadcastBattle(result, battle, "—— 對手行動 ——");
                }
                else
                {
                    battle.TurnNumber++;
                    BattleEngine.BeginPhase(battle, BattlePhase.Player);
                    BroadcastBattle(result, battle, "—— 回合 " + battle.TurnNumber + " ——");
                }

                BroadcastBattle(result, battle, BattleEngine.Render(battle));
            }
        }

        private void RunMonsterPhase(CommandResult result, BattleState battle)
        {
            BroadcastBattle(result, battle, "—— 敵方回合 ——");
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
                // 怪物沒有藥水，直接走戰棋規則
                ctx.HasPotion = false;
                var guard = 0;
                while (!monster.HasActed && monster.Alive && guard++ < 4)
                {
                    var cmd = _localAuto.Decide(ctx);
                    if (cmd.Type == ActionType.BattleMove && cmd.TargetX.HasValue && cmd.TargetY.HasValue)
                    {
                        BroadcastBattle(result, battle, BattleEngine.TryMove(battle, monster, cmd.TargetX.Value, cmd.TargetY.Value));
                    }
                    else if (cmd.Type == ActionType.Attack)
                    {
                        var target = BattleEngine.FindTarget(battle, monster, cmd.Argument, cmd.TargetX, cmd.TargetY);
                        if (target != null)
                        {
                            BroadcastBattle(result, battle, BattleEngine.TryAttack(battle, monster, target));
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
                var msg = partyWon ? "挑戰方獲勝！" : "應戰方獲勝！";
                foreach (var name in battle.PartyNames.Concat(battle.FoePlayerNames))
                {
                    var p = Find(name);
                    if (p == null) continue;
                    p.Character.Hp = p.Character.MaxHp;
                    result.Add(name, msg + " 雙方 HP 已在競技場回復。");
                    AppendLook(result, p);
                }
            }
            else
            {
                var tile = Map[battle.TileX, battle.TileY];
                if (partyWon)
                {
                    tile.Monsters.Clear();
                    tile.Description = tile.Description.Replace("這裡有怪物徘徊。", "戰鬥後的地面還留著腳印。");
                    var gold = 6 + _rng.Next(8) + battle.Depth * 2;
                    tile.GroundGold += gold;
                    tile.GroundItems.Add(LootGenerator.RollDrop(_rng, battle.Depth));
                    foreach (var name in battle.PartyNames)
                    {
                        var p = Find(name);
                        if (p == null) continue;
                        GrantExp(result, p, 8 + battle.Depth * 2);
                        result.Add(name, "戰鬥勝利！地上留下戰利品，輸入「撿起」。");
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
                        result.Add(name, "你們被打敗，被送回酒館休養。");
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
            BroadcastBattle(result, battle, player.Name + " 離線，視同倒下。");
            if (battle.Phase == BattlePhase.Ended)
            {
                FinishBattle(result, battle);
            }
        }

        private void GrantExp(CommandResult result, PlayerState player, int exp)
        {
            player.Character.Exp += exp;
            result.Add(player.Name, "獲得經驗 " + exp + "。");
            while (player.Character.Exp >= player.Character.ExpToNext())
            {
                player.Character.Exp -= player.Character.ExpToNext();
                player.Character.Level++;
                player.Character.MaxHp += 4;
                player.Character.Hp = player.Character.MaxHp;
                player.Character.BaseAtk += 1;
                player.Character.BaseDef += 1;
                result.Add(player.Name, "升級！現在是 Lv" + player.Character.Level + "。");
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

            // 怪物戰的 FoePlayerNames 是空的，PartyNames 已涵蓋玩家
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
