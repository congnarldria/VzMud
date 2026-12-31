using System.Collections.Generic;
using System.Text;

namespace Game.Core
{
    /// <summary>把伺服器狀態轉成 telnet 繁體中文文字。客戶端只負責顯示。</summary>
    public static class TextRenderer
    {
        public static string Help()
        {
            return
                "======== 指令說明 ========\n" +
                "【移動】北/南/東/西 或 n/s/e/w；前進/後退；左轉/右轉\n" +
                "【探索】看(look)、地圖(map)、打開(open)、撿起(get)、進入地城、回城\n" +
                "【角色】狀態(status)、背包(inv)、裝備 <名稱>、使用 <名稱>、休息\n" +
                "【隊伍】邀請 <名字>、接受、拒絕、隊伍、離隊\n" +
                "【戰鬥】移動 x y、攻擊 [目標]、待機；戰棋中也可用北南東西走一格\n" +
                "【競技】在競技場輸入 挑戰 <名字>\n" +
                "【模式】自動(auto) 本地掛機；手動(manual)；軍師(ai) 為 BYOK 預留\n" +
                "【其他】說 <文字>、在線(who)、說明(help)、離開遊戲(quit)\n" +
                "城鎮：廣場 -北→ 酒館；廣場 -東→ 地城入口；廣場 -南→ 競技場\n" +
                "酒館可 休息 回復 HP，也可 購買 藥水（10 金）。\n" +
                "所有判定都在伺服器進行，客戶端無法改座標、傷害或掉落。";
        }

        public static string Status(Character c, ControlMode mode)
        {
            var sb = new StringBuilder();
            sb.AppendLine("【" + c.Name + "】 Lv" + c.Level + "  EXP " + c.Exp + "/" + c.ExpToNext());
            sb.AppendLine("HP " + c.Hp + "/" + c.MaxHp + "  攻擊 " + c.TotalAtk + "  防禦 " + c.TotalDef + "  速度 " + c.Spd);
            sb.AppendLine("移動 " + c.MoveRange + "  射程 " + c.AttackRange + "  金幣 " + c.Gold);
            sb.AppendLine("武器：" + (c.Weapon != null ? c.Weapon.Describe() : "無"));
            sb.AppendLine("防具：" + (c.Armor != null ? c.Armor.Describe() : "無"));
            sb.Append("模式：" + ModeName(mode));
            return sb.ToString();
        }

        public static string Inventory(Character c)
        {
            if (c.Inventory.Count == 0)
            {
                return "背包是空的。";
            }

            var sb = new StringBuilder();
            sb.AppendLine("【背包】");
            for (var i = 0; i < c.Inventory.Count; i++)
            {
                sb.Append(i + 1).Append(". ").AppendLine(c.Inventory[i].Describe());
            }

            return sb.ToString().TrimEnd();
        }

        public static string ModeName(ControlMode mode)
        {
            switch (mode)
            {
                case ControlMode.LocalAuto: return "本地掛機 LocalAuto";
                case ControlMode.AiByok: return "AI 軍師 AI_BYOK";
                default: return "手動 Manual";
            }
        }

        public static string MiniMap(DungeonMap map, PlayerState player, IEnumerable<PlayerState> occupants)
        {
            var sb = new StringBuilder();
            sb.AppendLine("【小地圖】面向" + Directions.ToChinese(player.Character.Facing) +
                          "  位置(" + player.Character.X + "," + player.Character.Y + ")");
            var occ = new Dictionary<string, int>();
            foreach (var p in occupants)
            {
                if (!p.Online || p.Character.Area != AreaKind.Dungeon)
                {
                    continue;
                }

                var key = DungeonMap.Key(p.Character.X, p.Character.Y);
                int n;
                occ.TryGetValue(key, out n);
                occ[key] = n + 1;
            }

            for (var y = 0; y < map.Height; y++)
            {
                for (var x = 0; x < map.Width; x++)
                {
                    if (player.Character.X == x && player.Character.Y == y)
                    {
                        sb.Append(FacingGlyph(player.Character.Facing));
                        continue;
                    }

                    var key = DungeonMap.Key(x, y);
                    if (!player.Explored.Contains(key))
                    {
                        sb.Append(' ');
                        continue;
                    }

                    var tile = map[x, y];
                    if (!tile.Walkable)
                    {
                        sb.Append('#');
                    }
                    else if (tile.HasMonsters)
                    {
                        sb.Append('!');
                    }
                    else if (tile.Kind == TileKind.Chest && !tile.ChestOpened)
                    {
                        sb.Append('C');
                    }
                    else if (tile.Kind == TileKind.Start)
                    {
                        sb.Append('S');
                    }
                    else if (tile.Kind == TileKind.Exit)
                    {
                        sb.Append('E');
                    }
                    else if (occ.ContainsKey(key))
                    {
                        sb.Append('@');
                    }
                    else
                    {
                        sb.Append('.');
                    }
                }

                sb.AppendLine();
            }

            sb.Append("符號：箭頭=你  #牆  .地板  !怪  C箱  S入口  E出口  @其他冒險者");
            return sb.ToString();
        }

        private static char FacingGlyph(Direction facing)
        {
            switch (facing)
            {
                case Direction.North: return '^';
                case Direction.East: return '>';
                case Direction.South: return 'v';
                default: return '<';
            }
        }
    }
}
