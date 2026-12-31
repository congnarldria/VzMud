using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Game.Core
{
    public sealed partial class GameWorld
    {
        private void HandleMap(CommandResult result, PlayerState player)
        {
            if (player.Character.Area != AreaKind.Dungeon)
            {
                result.Add(player.Name, "城鎮沒有地城小地圖。進入地城後再輸入「地圖」。");
                return;
            }

            Reveal(player);
            result.Add(player.Name, TextRenderer.MiniMap(Map, player, _players.Values));
        }

        private void HandleSay(CommandResult result, PlayerState player, string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                result.Add(player.Name, "要說什麼？");
                return;
            }

            var line = player.Name + "：「" + text.Trim() + "」";
            result.Add(player.Name, line);
            result.Add(player.Name, line, player.PartyId != null ? MessageScope.Party : MessageScope.OthersOnTile);
        }

        private void HandleMove(CommandResult result, PlayerState player, Direction direction, bool updateFacing)
        {
            if (player.BattleId != null)
            {
                result.Add(player.Name, "戰鬥中請用戰棋指令移動。");
                return;
            }

            if (!CanLeadExploration(player) && player.PartyId != null)
            {
                result.Add(player.Name, "隊伍移動由隊長決定。你目前是隊員。");
                result.Ok = false;
                return;
            }

            if (player.Character.Area == AreaKind.Town)
            {
                MoveTown(result, player, direction);
                return;
            }

            var members = PartyMembers(player).Where(p => p.Online).ToList();
            int dx, dy;
            Directions.Offset(direction, out dx, out dy);
            var nx = player.Character.X + dx;
            var ny = player.Character.Y + dy;
            if (!Map.Walkable(nx, ny))
            {
                result.Add(player.Name, "那邊是牆，無法前進。");
                result.Ok = false;
                return;
            }

            var destCount = CountOnTile(nx, ny);
            if (destCount + members.Count > DungeonMap.MaxOccupantsPerTile)
            {
                result.Add(player.Name, "那一格已有太多冒險者（每格最多 " + DungeonMap.MaxOccupantsPerTile + " 人）。");
                result.Ok = false;
                return;
            }

            foreach (var m in members)
            {
                m.Character.X = nx;
                m.Character.Y = ny;
                if (updateFacing)
                {
                    m.Character.Facing = direction;
                }

                Reveal(m);
            }

            var tile = Map[nx, ny];
            if (tile.Depth > player.Character.DeepestDepth)
            {
                foreach (var m in members)
                {
                    m.Character.DeepestDepth = Math.Max(m.Character.DeepestDepth, tile.Depth);
                }
            }

            foreach (var m in members)
            {
                result.Add(m.Name, "隊伍向" + Directions.ToChinese(direction) + "移動。");
                AppendLook(result, m);
            }

            if (tile.HasMonsters)
            {
                StartMonsterBattle(result, members, tile);
            }
        }

        private void TurnParty(CommandResult result, PlayerState player, Direction facing)
        {
            if (!CanLeadExploration(player) && player.PartyId != null)
            {
                result.Add(player.Name, "面向由隊長調整。");
                result.Ok = false;
                return;
            }

            foreach (var m in PartyMembers(player))
            {
                m.Character.Facing = facing;
                result.Add(m.Name, "你轉向" + Directions.ToChinese(facing) + "。");
            }
        }

        private void MoveTown(CommandResult result, PlayerState player, Direction direction)
        {
            var room = player.Character.TownRoom;
            TownRoom next = room;
            var moved = false;
            if (room == TownRoom.Square)
            {
                if (direction == Direction.North) { next = TownRoom.Tavern; moved = true; }
                else if (direction == Direction.East) { next = TownRoom.DungeonGate; moved = true; }
                else if (direction == Direction.South) { next = TownRoom.Arena; moved = true; }
            }
            else if (room == TownRoom.Tavern && direction == Direction.South)
            {
                next = TownRoom.Square; moved = true;
            }
            else if (room == TownRoom.DungeonGate && direction == Direction.West)
            {
                next = TownRoom.Square; moved = true;
            }
            else if (room == TownRoom.Arena && direction == Direction.North)
            {
                next = TownRoom.Square; moved = true;
            }

            if (!moved)
            {
                result.Add(player.Name, "這個方向沒有出路。");
                result.Ok = false;
                return;
            }

            var members = PartyMembers(player).Where(p => p.Online).ToList();
            foreach (var m in members)
            {
                m.Character.TownRoom = next;
                m.Character.Facing = direction;
                result.Add(m.Name, "你們來到" + TownName(next) + "。");
                AppendLook(result, m);
            }
        }

        private void EnterDungeon(CommandResult result, PlayerState player)
        {
            if (player.Character.Area == AreaKind.Dungeon)
            {
                result.Add(player.Name, "你已經在地城裡。");
                return;
            }

            if (player.Character.TownRoom != TownRoom.DungeonGate && player.Character.TownRoom != TownRoom.Square)
            {
                result.Add(player.Name, "請先到廣場或地城入口，再輸入「進入地城」。");
                result.Ok = false;
                return;
            }

            if (!CanLeadExploration(player) && player.PartyId != null)
            {
                result.Add(player.Name, "請由隊長帶隊進入地城。");
                result.Ok = false;
                return;
            }

            var members = PartyMembers(player).Where(p => p.Online).ToList();
            if (CountOnTile(Map.StartX, Map.StartY) + members.Count > DungeonMap.MaxOccupantsPerTile)
            {
                result.Add(player.Name, "入口太擠了，稍後再進去。");
                result.Ok = false;
                return;
            }

            foreach (var m in members)
            {
                m.Character.Area = AreaKind.Dungeon;
                m.Character.X = Map.StartX;
                m.Character.Y = Map.StartY;
                m.Character.Facing = Direction.East;
                Reveal(m);
            }

            foreach (var m in members)
            {
                result.Add(m.Name, "你們踏入陰暗的地城。");
                AppendLook(result, m);
            }
        }

        private void LeaveDungeon(CommandResult result, PlayerState player)
        {
            if (player.Character.Area != AreaKind.Dungeon)
            {
                result.Add(player.Name, "你已經在城鎮。");
                return;
            }

            var tile = Map[player.Character.X, player.Character.Y];
            if (tile.Kind != TileKind.Start && tile.Kind != TileKind.Exit)
            {
                result.Add(player.Name, "只有入口或深處石門可以回城。");
                result.Ok = false;
                return;
            }

            if (!CanLeadExploration(player) && player.PartyId != null)
            {
                result.Add(player.Name, "請由隊長帶隊回城。");
                result.Ok = false;
                return;
            }

            foreach (var m in PartyMembers(player).Where(p => p.Online))
            {
                m.Character.Area = AreaKind.Town;
                m.Character.TownRoom = TownRoom.DungeonGate;
                result.Add(m.Name, "你們回到地城入口。");
                AppendLook(result, m);
            }
        }

        private void OpenChest(CommandResult result, PlayerState player)
        {
            if (player.Character.Area != AreaKind.Dungeon)
            {
                result.Add(player.Name, "這裡沒有寶箱。");
                return;
            }

            var tile = Map[player.Character.X, player.Character.Y];
            if (tile.Kind != TileKind.Chest || tile.ChestOpened)
            {
                result.Add(player.Name, "這裡沒有可打開的寶箱。");
                result.Ok = false;
                return;
            }

            tile.ChestOpened = true;
            var gold = 8 + _rng.Next(10) + tile.Depth * 3;
            tile.GroundGold += gold;
            tile.GroundItems.Add(LootGenerator.RollDrop(_rng, tile.Depth));
            result.Add(player.Name, "寶箱打開了，地上出現金幣與物品。輸入「撿起」。", MessageScope.Tile);
        }

        private void Pickup(CommandResult result, PlayerState player, string argument)
        {
            if (player.Character.Area != AreaKind.Dungeon)
            {
                result.Add(player.Name, "這裡沒有可撿的東西。");
                return;
            }

            var tile = Map[player.Character.X, player.Character.Y];
            if (tile.GroundItems.Count == 0 && tile.GroundGold <= 0)
            {
                result.Add(player.Name, "地上什麼都沒有。");
                result.Ok = false;
                return;
            }

            if (tile.GroundGold > 0)
            {
                player.Character.Gold += tile.GroundGold;
                result.Add(player.Name, "你撿起 " + tile.GroundGold + " 金幣。");
                tile.GroundGold = 0;
            }

            if (!string.IsNullOrWhiteSpace(argument))
            {
                var item = tile.GroundItems.FirstOrDefault(i =>
                    i.Name.IndexOf(argument, StringComparison.OrdinalIgnoreCase) >= 0);
                if (item == null)
                {
                    result.Add(player.Name, "地上沒有那樣東西。");
                    return;
                }

                tile.GroundItems.Remove(item);
                LootGenerator.ClampToDepth(item);
                player.Character.Inventory.Add(item);
                result.Add(player.Name, "你撿起了 " + item.Describe() + "。");
                return;
            }

            foreach (var item in tile.GroundItems.ToList())
            {
                LootGenerator.ClampToDepth(item);
                player.Character.Inventory.Add(item);
                result.Add(player.Name, "你撿起了 " + item.Describe() + "。");
            }

            tile.GroundItems.Clear();
        }

        private void Equip(CommandResult result, PlayerState player, string argument)
        {
            var item = FindInventory(player.Character, argument);
            if (item == null)
            {
                result.Add(player.Name, "背包裡沒有這件裝備。");
                result.Ok = false;
                return;
            }

            LootGenerator.ClampToDepth(item);
            if (item.Kind == ItemKind.Weapon)
            {
                player.Character.Weapon = item;
                result.Add(player.Name, "你裝備了 " + item.Name + "。");
            }
            else if (item.Kind == ItemKind.Armor)
            {
                player.Character.Armor = item;
                result.Add(player.Name, "你裝備了 " + item.Name + "。");
            }
            else
            {
                result.Add(player.Name, "這不是可裝備的物品。");
                result.Ok = false;
            }
        }

        private void UseItem(CommandResult result, PlayerState player, string argument)
        {
            var item = FindInventory(player.Character, string.IsNullOrWhiteSpace(argument) ? "藥水" : argument);
            if (item == null || item.Kind != ItemKind.Potion)
            {
                result.Add(player.Name, "沒有可用的藥水。");
                result.Ok = false;
                return;
            }

            player.Character.Inventory.Remove(item);
            var before = player.Character.Hp;
            player.Character.Hp = Math.Min(player.Character.MaxHp, player.Character.Hp + item.HealAmount);
            if (player.BattleId != null && _battles.ContainsKey(player.BattleId))
            {
                var unit = _battles[player.BattleId].FindUnit(player.Name);
                if (unit != null)
                {
                    unit.Hp = player.Character.Hp;
                }
            }

            result.Add(player.Name, "你喝下" + item.Name + "，HP " + before + " → " + player.Character.Hp + "。");
        }

        private void Rest(CommandResult result, PlayerState player)
        {
            if (player.Character.Area != AreaKind.Town || player.Character.TownRoom != TownRoom.Tavern)
            {
                result.Add(player.Name, "只有酒館可以休息。");
                result.Ok = false;
                return;
            }

            player.Character.Hp = player.Character.MaxHp;
            result.Add(player.Name, "你在酒館休息，HP 完全回復。");
        }

        private void BuyPotion(CommandResult result, PlayerState player)
        {
            if (player.Character.Area != AreaKind.Town || player.Character.TownRoom != TownRoom.Tavern)
            {
                result.Add(player.Name, "只有酒館出售藥水。");
                result.Ok = false;
                return;
            }

            if (player.Character.Gold < PotionPrice)
            {
                result.Add(player.Name, "金幣不足（需要 " + PotionPrice + "）。");
                result.Ok = false;
                return;
            }

            player.Character.Gold -= PotionPrice;
            var potion = LootGenerator.CreatePotion(Math.Max(1, player.Character.DeepestDepth));
            player.Character.Inventory.Add(potion);
            result.Add(player.Name, "你買下 " + potion.Describe() + "，剩餘金幣 " + player.Character.Gold + "。");
        }

        private void SetMode(CommandResult result, PlayerState player, ControlMode mode)
        {
            player.Character.Mode = mode;
            if (mode == ControlMode.AiByok && AiProvider == null)
            {
                result.Add(player.Name, "尚未設定可用的 AI 金鑰，軍師模式會在決策時自動改用本地掛機。");
            }

            result.Add(player.Name, "操作模式改為 " + TextRenderer.ModeName(mode) + "。");
        }

        private void AppendLook(CommandResult result, PlayerState player)
        {
            result.Add(player.Name, DescribePlace(player));
        }

        private string DescribePlace(PlayerState player)
        {
            var c = player.Character;
            var sb = new StringBuilder();
            if (player.BattleId != null && _battles.ContainsKey(player.BattleId))
            {
                sb.AppendLine(BattleEngine.Render(_battles[player.BattleId]));
                sb.Append("輸入：移動 x y、攻擊 <目標>、待機、使用 藥水");
                return sb.ToString();
            }

            if (c.Area == AreaKind.Town)
            {
                sb.AppendLine("【" + TownName(c.TownRoom) + "】");
                sb.AppendLine(TownDescription(c.TownRoom));
                sb.AppendLine("出口：" + TownExits(c.TownRoom));
                var people = PeopleHere(player);
                if (people.Count > 0)
                {
                    sb.AppendLine("在場：" + string.Join("、", people));
                }

                return sb.ToString().TrimEnd();
            }

            Reveal(player);
            var tile = Map[c.X, c.Y];
            sb.AppendLine("【地城 (" + c.X + "," + c.Y + ") 深度" + tile.Depth + "】面向" + Directions.ToChinese(c.Facing));
            sb.AppendLine(tile.Description);
            var exits = Map.Exits(c.X, c.Y).Select(Directions.ToChinese);
            sb.AppendLine("出口：" + string.Join("、", exits));
            if (tile.HasMonsters)
            {
                sb.AppendLine("怪物：" + string.Join("、", tile.Monsters.Select(m => m.Name)));
            }

            if (tile.Kind == TileKind.Chest && !tile.ChestOpened)
            {
                sb.AppendLine("這裡有一只寶箱。");
            }

            if (tile.GroundGold > 0 || tile.GroundItems.Count > 0)
            {
                sb.Append("地上：");
                if (tile.GroundGold > 0) sb.Append(tile.GroundGold + " 金幣 ");
                foreach (var item in tile.GroundItems) sb.Append(item.Name + " ");
                sb.AppendLine();
            }

            var here = PeopleHere(player);
            if (here.Count > 0)
            {
                sb.AppendLine("在場：" + string.Join("、", here));
            }

            sb.Append("隊伍人數 " + PartyMembers(player).Count + "／本格 " + CountOnTile(c.X, c.Y) + "/" + DungeonMap.MaxOccupantsPerTile);
            return sb.ToString();
        }

        private List<string> PeopleHere(PlayerState player)
        {
            return _players.Values
                .Where(p => p.Online && p.Name != player.Name && SamePlace(p, player))
                .Select(p => p.Name)
                .ToList();
        }

        private static bool SamePlace(PlayerState a, PlayerState b)
        {
            if (a.Character.Area != b.Character.Area)
            {
                return false;
            }

            if (a.Character.Area == AreaKind.Town)
            {
                return a.Character.TownRoom == b.Character.TownRoom;
            }

            return a.Character.X == b.Character.X && a.Character.Y == b.Character.Y;
        }

        private int CountOnTile(int x, int y)
        {
            return _players.Values.Count(p =>
                p.Online && p.Character.Area == AreaKind.Dungeon && p.Character.X == x && p.Character.Y == y);
        }

        private void Reveal(PlayerState player)
        {
            if (player.Character.Area != AreaKind.Dungeon)
            {
                return;
            }

            var cx = player.Character.X;
            var cy = player.Character.Y;
            for (var y = cy - 2; y <= cy + 2; y++)
            {
                for (var x = cx - 2; x <= cx + 2; x++)
                {
                    if (Map.InBounds(x, y) && Directions.Manhattan(cx, cy, x, y) <= 2)
                    {
                        player.Explored.Add(DungeonMap.Key(x, y));
                    }
                }
            }
        }

        private static Item? FindInventory(Character c, string argument)
        {
            if (string.IsNullOrWhiteSpace(argument))
            {
                return c.Inventory.FirstOrDefault();
            }

            return c.Inventory.FirstOrDefault(i =>
                i.Name.IndexOf(argument, StringComparison.OrdinalIgnoreCase) >= 0 ||
                (argument.Contains("藥水") && i.Kind == ItemKind.Potion));
        }

        private static string TownName(TownRoom room)
        {
            switch (room)
            {
                case TownRoom.Tavern: return "酒館";
                case TownRoom.DungeonGate: return "地城入口";
                case TownRoom.Arena: return "競技場";
                default: return "城鎮廣場";
            }
        }

        private static string TownDescription(TownRoom room)
        {
            switch (room)
            {
                case TownRoom.Tavern:
                    return "爐火溫暖。老闆擦著杯子，牆上貼著懸賞。可「休息」或「購買 藥水」。";
                case TownRoom.DungeonGate:
                    return "巨大的石門通往地下。輸入「進入地城」開始探索。";
                case TownRoom.Arena:
                    return "沙地上留著舊日劍痕。輸入「挑戰 <名字>」與其他隊伍用同一套戰棋對決。";
                default:
                    return "冒險者來往的廣場。北面是酒館，東面是地城入口，南面是競技場。";
            }
        }

        private static string TownExits(TownRoom room)
        {
            switch (room)
            {
                case TownRoom.Tavern: return "南（廣場）";
                case TownRoom.DungeonGate: return "西（廣場）";
                case TownRoom.Arena: return "北（廣場）";
                default: return "北（酒館）、東（地城入口）、南（競技場）";
            }
        }
    }
}
