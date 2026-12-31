using System;
using System.Collections.Generic;
using System.Text;

namespace Game.Core
{
    /// <summary>
    /// FEH 風格小棋盤戰鬥：先移動再攻擊。所有距離、佔格、傷害都在此驗證。
    /// 預設 8x6（任務示例為 6x8，此處取較寬的 telnet 顯示）。
    /// </summary>
    public static class BattleEngine
    {
        public const int DefaultWidth = 8;
        public const int DefaultHeight = 6;

        public static BattleState CreatePartyVsMonsters(
            IList<Character> party,
            IList<MonsterSpawn> monsters,
            int tileX,
            int tileY,
            int depth)
        {
            var battle = NewBoard();
            battle.TileX = tileX;
            battle.TileY = tileY;
            battle.Depth = depth;
            PlaceParty(battle, party, BattleSide.Party, 0);
            PlaceMonsters(battle, monsters);
            return battle;
        }

        public static BattleState CreateArena(IList<Character> sideA, IList<Character> sideB)
        {
            var battle = NewBoard();
            battle.IsArena = true;
            PlaceParty(battle, sideA, BattleSide.Party, 0);
            PlaceParty(battle, sideB, BattleSide.Foe, 1);
            foreach (var c in sideA)
            {
                battle.PartyNames.Add(c.Name);
            }

            foreach (var c in sideB)
            {
                battle.FoePlayerNames.Add(c.Name);
            }

            return battle;
        }

        public static string TryMove(BattleState battle, BattleUnit unit, int x, int y)
        {
            if (battle.Phase == BattlePhase.Ended)
            {
                return "戰鬥已結束。";
            }

            if (!unit.Alive)
            {
                return "你已倒下，無法移動。";
            }

            if (unit.HasActed)
            {
                return "本回合已行動完畢。";
            }

            if (unit.HasMoved)
            {
                return "本回合已經移動過。";
            }

            if (!battle.InBounds(x, y) || battle.Blocked[x, y])
            {
                return "無法移動到該格。";
            }

            var occupant = battle.UnitAt(x, y);
            if (occupant != null && occupant != unit)
            {
                return "該格已有單位。";
            }

            if (unit.X == x && unit.Y == y)
            {
                unit.HasMoved = true;
                return unit.DisplayName + " 原地待命。";
            }

            var dist = PathDistance(battle, unit, x, y);
            if (dist < 0 || dist > unit.MoveRange)
            {
                return "超出移動範圍（移動力 " + unit.MoveRange + "）。";
            }

            unit.X = x;
            unit.Y = y;
            unit.HasMoved = true;
            return unit.DisplayName + " 移動到 (" + x + "," + y + ")。";
        }

        public static string TryMoveStep(BattleState battle, BattleUnit unit, Direction direction)
        {
            int dx, dy;
            Directions.Offset(direction, out dx, out dy);
            return TryMove(battle, unit, unit.X + dx, unit.Y + dy);
        }

        public static string TryAttack(BattleState battle, BattleUnit attacker, BattleUnit defender)
        {
            if (battle.Phase == BattlePhase.Ended)
            {
                return "戰鬥已結束。";
            }

            if (!attacker.Alive)
            {
                return "你已倒下，無法攻擊。";
            }

            if (attacker.HasActed)
            {
                return "本回合已行動完畢。";
            }

            if (defender == null || !defender.Alive)
            {
                return "找不到攻擊目標。";
            }

            if (defender.Side == attacker.Side)
            {
                return "不能攻擊同伴。";
            }

            var dist = Directions.Manhattan(attacker.X, attacker.Y, defender.X, defender.Y);
            if (dist < 1 || dist > attacker.AttackRange)
            {
                return "目標不在攻擊範圍內（射程 " + attacker.AttackRange + "）。";
            }

            var dmg = Math.Max(1, attacker.Atk - defender.Def);
            defender.Hp -= dmg;
            if (defender.Hp < 0)
            {
                defender.Hp = 0;
            }

            attacker.HasMoved = true;
            attacker.HasActed = true;

            var text = attacker.DisplayName + " 攻擊 " + defender.DisplayName + "，造成 " + dmg + " 傷害。";
            if (!defender.Alive)
            {
                text += defender.DisplayName + " 倒下了。";
            }
            else
            {
                text += defender.DisplayName + " 剩餘 HP " + defender.Hp + "/" + defender.MaxHp + "。";
            }

            CheckEnd(battle);
            return text;
        }

        public static void Wait(BattleUnit unit)
        {
            unit.HasMoved = true;
            unit.HasActed = true;
        }

        public static bool AllSideActed(BattleState battle, BattleSide side)
        {
            foreach (var u in battle.Units)
            {
                if (u.Alive && u.Side == side && !u.HasActed)
                {
                    return false;
                }
            }

            return true;
        }

        public static void BeginPhase(BattleState battle, BattlePhase phase)
        {
            battle.Phase = phase;
            foreach (var u in battle.Units)
            {
                u.HasMoved = false;
                u.HasActed = !u.Alive;
            }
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
                battle.WinnerSide = partyAlive ? "party" : "foe";
            }
        }

        public static BattleUnit? FindTarget(BattleState battle, BattleUnit attacker, string argument, int? x, int? y)
        {
            if (x.HasValue && y.HasValue)
            {
                return battle.UnitAt(x.Value, y.Value);
            }

            if (!string.IsNullOrWhiteSpace(argument))
            {
                BattleUnit? partial = null;
                foreach (var u in battle.Units)
                {
                    if (!u.Alive || u.Side == attacker.Side)
                    {
                        continue;
                    }

                    if (string.Equals(u.DisplayName, argument, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(u.Id, argument, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(u.Glyph, argument, StringComparison.OrdinalIgnoreCase))
                    {
                        return u;
                    }

                    if (u.DisplayName.IndexOf(argument, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        partial = u;
                    }
                }

                if (partial != null)
                {
                    return partial;
                }
            }

            // 未指定目標時，自動選擇射程內最近的敵人
            BattleUnit? best = null;
            var bestDist = int.MaxValue;
            foreach (var u in battle.Units)
            {
                if (!u.Alive || u.Side == attacker.Side)
                {
                    continue;
                }

                var d = Directions.Manhattan(attacker.X, attacker.Y, u.X, u.Y);
                if (d <= attacker.AttackRange && d < bestDist)
                {
                    best = u;
                    bestDist = d;
                }
            }

            return best;
        }

        public static string Render(BattleState battle)
        {
            var sb = new StringBuilder();
            sb.AppendLine("【戰棋 " + battle.Width + "x" + battle.Height + "】回合 " + battle.TurnNumber +
                          "  階段：" + (battle.Phase == BattlePhase.Player ? "我方" : battle.Phase == BattlePhase.Enemy ? "敵方" : "結束"));
            sb.Append("   ");
            for (var x = 0; x < battle.Width; x++)
            {
                sb.Append(x).Append(' ');
            }

            sb.AppendLine();
            for (var y = 0; y < battle.Height; y++)
            {
                sb.Append(y).Append("  ");
                for (var x = 0; x < battle.Width; x++)
                {
                    var u = battle.UnitAt(x, y);
                    if (u != null)
                    {
                        sb.Append(u.Glyph).Append(' ');
                    }
                    else if (battle.Blocked[x, y])
                    {
                        sb.Append("# ");
                    }
                    else
                    {
                        sb.Append(". ");
                    }
                }

                sb.AppendLine();
            }

            sb.AppendLine("圖例：");
            foreach (var u in battle.Units)
            {
                if (!u.Alive)
                {
                    continue;
                }

                sb.Append("  ").Append(u.Glyph).Append(' ').Append(u.DisplayName)
                    .Append(" HP ").Append(u.Hp).Append('/').Append(u.MaxHp)
                    .Append(" 位置(").Append(u.X).Append(',').Append(u.Y).Append(')')
                    .Append(u.HasActed ? " [已行動]" : "")
                    .AppendLine();
            }

            return sb.ToString().TrimEnd();
        }

        public static int PathDistance(BattleState battle, BattleUnit mover, int tx, int ty)
        {
            var w = battle.Width;
            var h = battle.Height;
            var dist = new int[w, h];
            for (var x = 0; x < w; x++)
            {
                for (var y = 0; y < h; y++)
                {
                    dist[x, y] = -1;
                }
            }

            var qx = new Queue<int>();
            var qy = new Queue<int>();
            qx.Enqueue(mover.X);
            qy.Enqueue(mover.Y);
            dist[mover.X, mover.Y] = 0;
            while (qx.Count > 0)
            {
                var x = qx.Dequeue();
                var y = qy.Dequeue();
                if (x == tx && y == ty)
                {
                    return dist[x, y];
                }

                for (var i = 0; i < 4; i++)
                {
                    int dx, dy;
                    Directions.Offset((Direction)i, out dx, out dy);
                    var nx = x + dx;
                    var ny = y + dy;
                    if (!battle.InBounds(nx, ny) || battle.Blocked[nx, ny] || dist[nx, ny] >= 0)
                    {
                        continue;
                    }

                    var occ = battle.UnitAt(nx, ny);
                    if (occ != null && occ != mover)
                    {
                        // 可穿越同伴，不可穿越敵人，也不可停在任何活人格子（終點另判）
                        if (occ.Side != mover.Side)
                        {
                            continue;
                        }

                        if (!(nx == tx && ny == ty))
                        {
                            dist[nx, ny] = dist[x, y] + 1;
                            qx.Enqueue(nx);
                            qy.Enqueue(ny);
                        }

                        continue;
                    }

                    dist[nx, ny] = dist[x, y] + 1;
                    qx.Enqueue(nx);
                    qy.Enqueue(ny);
                }
            }

            return dist[tx, ty];
        }

        private static BattleState NewBoard()
        {
            var battle = new BattleState
            {
                Width = DefaultWidth,
                Height = DefaultHeight,
                Blocked = new bool[DefaultWidth, DefaultHeight]
            };
            // 少量掩體，讓戰棋不是完全空地
            battle.Blocked[3, 2] = true;
            battle.Blocked[4, 3] = true;
            return battle;
        }

        private static void PlaceParty(BattleState battle, IList<Character> party, BattleSide side, int teamIndex)
        {
            var slots = teamIndex == 0
                ? new[] { (0, 1), (0, 2), (0, 3), (1, 2) }
                : new[] { (7, 1), (7, 2), (7, 3), (6, 2) };
            var glyphs = teamIndex == 0
                ? new[] { "A", "B", "C", "D" }
                : new[] { "W", "X", "Y", "Z" };

            for (var i = 0; i < party.Count && i < 4; i++)
            {
                var c = party[i];
                var slot = slots[i];
                battle.Units.Add(new BattleUnit
                {
                    Id = c.Name,
                    DisplayName = c.Name,
                    Glyph = glyphs[i],
                    Side = side,
                    OwnerPlayerName = c.Name,
                    X = slot.Item1,
                    Y = slot.Item2,
                    Hp = Math.Max(1, c.Hp),
                    MaxHp = c.MaxHp,
                    Atk = c.TotalAtk,
                    Def = c.TotalDef,
                    Spd = c.Spd,
                    MoveRange = c.MoveRange,
                    AttackRange = c.AttackRange,
                    IsMonster = false
                });
                if (side == BattleSide.Party && !battle.PartyNames.Contains(c.Name))
                {
                    battle.PartyNames.Add(c.Name);
                }
            }
        }

        private static void PlaceMonsters(BattleState battle, IList<MonsterSpawn> monsters)
        {
            var slots = new[] { (7, 1), (7, 3), (6, 2), (7, 4) };
            var glyphs = new[] { "1", "2", "3", "4" };
            for (var i = 0; i < monsters.Count && i < 4; i++)
            {
                var m = monsters[i];
                var slot = slots[i];
                battle.Units.Add(new BattleUnit
                {
                    Id = "m" + i + "-" + m.TemplateId,
                    DisplayName = m.Name,
                    Glyph = glyphs[i],
                    Side = BattleSide.Foe,
                    X = slot.Item1,
                    Y = slot.Item2,
                    Hp = m.Hp,
                    MaxHp = m.MaxHp,
                    Atk = m.Atk,
                    Def = m.Def,
                    Spd = m.Spd,
                    MoveRange = m.MoveRange,
                    AttackRange = m.AttackRange,
                    IsMonster = true
                });
            }
        }
    }
}
