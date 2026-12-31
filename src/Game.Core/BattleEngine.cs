using System;
using System.Collections.Generic;
using System.Text;

namespace Game.Core
{
    /// <summary>
    /// FEH-style tactics board: move, then attack. Distance, occupancy, and damage are all validated here.
    /// Default board is 8x6 for a wider telnet display.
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
            return TryMove(battle, unit, x, y, "en");
        }

        public static string TryMove(BattleState battle, BattleUnit unit, int x, int y, string lang)
        {
            if (battle.Phase == BattlePhase.Ended)
            {
                return Loc.T(lang, "battle.ended");
            }

            if (!unit.Alive)
            {
                return Loc.T(lang, "battle.downMove");
            }

            if (unit.HasActed)
            {
                return Loc.T(lang, "battle.acted");
            }

            if (unit.HasMoved)
            {
                return Loc.T(lang, "battle.moved");
            }

            if (!battle.InBounds(x, y) || battle.Blocked[x, y])
            {
                return Loc.T(lang, "battle.badTile");
            }

            var occupant = battle.UnitAt(x, y);
            if (occupant != null && occupant != unit)
            {
                return Loc.T(lang, "battle.occupied");
            }

            if (unit.X == x && unit.Y == y)
            {
                unit.HasMoved = true;
                return Loc.F(lang, "battle.stay", Display(unit, lang));
            }

            var dist = PathDistance(battle, unit, x, y);
            if (dist < 0 || dist > unit.MoveRange)
            {
                return Loc.F(lang, "battle.range", unit.MoveRange);
            }

            unit.X = x;
            unit.Y = y;
            unit.HasMoved = true;
            return Loc.F(lang, "battle.movedTo", Display(unit, lang), x, y);
        }

        public static string TryMoveStep(BattleState battle, BattleUnit unit, Direction direction)
        {
            return TryMoveStep(battle, unit, direction, "en");
        }

        public static string TryMoveStep(BattleState battle, BattleUnit unit, Direction direction, string lang)
        {
            int dx, dy;
            Directions.Offset(direction, out dx, out dy);
            return TryMove(battle, unit, unit.X + dx, unit.Y + dy, lang);
        }

        public static string TryMoveDelta(BattleState battle, BattleUnit unit, int dx, int dy, string lang)
        {
            return TryMove(battle, unit, unit.X + dx, unit.Y + dy, lang);
        }

        public static string TryAttack(BattleState battle, BattleUnit attacker, BattleUnit defender)
        {
            return TryAttack(battle, attacker, defender, "en");
        }

        public static string TryAttack(BattleState battle, BattleUnit attacker, BattleUnit defender, string lang)
        {
            if (battle.Phase == BattlePhase.Ended)
            {
                return Loc.T(lang, "battle.ended");
            }

            if (!attacker.Alive)
            {
                return Loc.T(lang, "battle.downAtk");
            }

            if (attacker.HasActed)
            {
                return Loc.T(lang, "battle.acted");
            }

            if (defender == null || !defender.Alive)
            {
                return Loc.T(lang, "battle.noTarget");
            }

            if (defender.Side == attacker.Side)
            {
                return Loc.T(lang, "battle.ally");
            }

            var dist = Directions.Manhattan(attacker.X, attacker.Y, defender.X, defender.Y);
            if (dist < 1 || dist > attacker.AttackRange)
            {
                return Loc.F(lang, "battle.outOfRange", attacker.AttackRange);
            }

            var dmg = Math.Max(1, attacker.Atk - defender.Def);
            defender.Hp -= dmg;
            if (defender.Hp < 0)
            {
                defender.Hp = 0;
            }

            attacker.HasMoved = true;
            attacker.HasActed = true;

            var text = Loc.F(lang, "battle.hit", Display(attacker, lang), Display(defender, lang), dmg);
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
            if (x.HasValue && y.HasValue)
            {
                return battle.UnitAt(x.Value, y.Value);
            }

            if (!string.IsNullOrWhiteSpace(argument))
            {
                var foes = new System.Collections.Generic.List<BattleUnit>();
                foreach (var u in battle.Units)
                {
                    if (u.Alive && u.Side != attacker.Side)
                    {
                        foes.Add(u);
                    }
                }

                var match = TargetResolver.Resolve(foes, TargetResolver.UnitIds, argument, lang);
                if (!match.Success)
                {
                    error = match.Error;
                    return null;
                }

                return match.Value;
            }

            // With no named target, pick the nearest foe already in range.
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
            return Render(battle, "en");
        }

        public static string Render(BattleState battle, string lang)
        {
            var sb = new StringBuilder();
            var phase = battle.Phase == BattlePhase.Player
                ? Loc.T(lang, "battle.phase.player")
                : battle.Phase == BattlePhase.Enemy ? Loc.T(lang, "battle.phase.enemy") : Loc.T(lang, "battle.phase.ended");
            sb.AppendLine(Loc.F(lang, "battle.title", battle.Width, battle.Height, battle.TurnNumber, phase));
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

            sb.AppendLine(Loc.T(lang, "battle.legend"));
            foreach (var u in battle.Units)
            {
                if (!u.Alive)
                {
                    continue;
                }

                sb.AppendLine(Loc.F(
                    lang,
                    "battle.unit",
                    u.Glyph,
                    Display(u, lang),
                    u.Hp,
                    u.MaxHp,
                    u.X,
                    u.Y,
                    u.HasActed ? Loc.T(lang, "battle.actedMark") : ""));
            }

            return sb.ToString().TrimEnd();
        }

        public static string Display(BattleUnit unit, string lang)
        {
            if (unit.IsMonster)
            {
                return Loc.MonsterName(lang, string.IsNullOrEmpty(unit.TemplateId) ? "goblin" : unit.TemplateId);
            }

            return unit.DisplayName;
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
                        // Allies may be passed; enemies may not. Stopping on any living unit is rejected later.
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
            // A little cover so the board is not completely open.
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
                    TemplateId = m.TemplateId,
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
