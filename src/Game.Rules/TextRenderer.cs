using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Game.Core
{
    /// <summary>Turns server state into telnet text. Clients only display what the server sends.</summary>
    public static class TextRenderer
    {
        public static string Help()
        {
            return Help("en", "");
        }

        public static string Help(string lang, string topic)
        {
            if (string.IsNullOrWhiteSpace(topic))
            {
                var brief = Loc.IsChinese(lang)
                    ? "遮蔽：ignore | ignore <字詞或句子> | unignore <字詞或句子> | unignore all（詳見 help ignore）"
                    : "Filter spam: ignore | ignore <word or phrase> | unignore <word or phrase> | unignore all (see help ignore)";
                return Loc.T(lang, "help") + (char)10 + brief;
            }

            var key = "help." + topic.Trim().ToLowerInvariant();
            if (key == "help.out") key = "help.leave";
            if (key == "help.ignore" || key == "help.unignore") return IgnoreFilter.Help(lang);
            if (key == "help.social")
            {
                var social = Loc.T(lang, key);
                return social == key ? IgnoreFilter.Help(lang) : social + (char)10 + IgnoreFilter.Help(lang);
            }
            var text = Loc.T(lang, key);
            if (text == key)
            {
                return Loc.T(lang, "help");
            }

            return text;
        }

        public static string Status(Character c, ControlMode mode)
        {
            return Status(c, mode, c.Lang);
        }

        public static string Status(Character c, ControlMode mode, string lang)
        {
            return Status(c, mode, lang, "");
        }

        public static string Status(Character c, ControlMode mode, string lang, string tag)
        {
            var sb = new StringBuilder();
            CharacterStats.Ensure(c);
            var name = string.IsNullOrEmpty(tag) ? c.Name : c.Name + " " + tag;
            sb.AppendLine(Loc.F(lang, "status.line1", name, c.Level, c.Exp, c.ExpToNext()));
            sb.AppendLine(CharacterStats.FormatScore(c, lang));
            sb.AppendLine(Loc.F(lang, "status.line2", c.Hp, c.MaxHp + c.GearHpBonus, c.TotalAtk, c.TotalDef, c.Spd));
            sb.AppendLine(Loc.F(lang, "status.line3", c.MoveRange, c.AttackRange, c.Gold));
            sb.AppendLine(Loc.F(lang, "status.mana", c.Mana, c.MaxMana));
            sb.AppendLine(Loc.F(lang, "status.weapon", c.Weapon != null ? ColorMarkup.Strip(EntityLabel.Item(c.Weapon, lang, 1, 1)) : Loc.T(lang, "status.none")));
            sb.AppendLine(Loc.F(lang, "status.armor", c.Armor != null ? ColorMarkup.Strip(EntityLabel.Item(c.Armor, lang, 1, 1)) : Loc.T(lang, "status.none")));
            sb.Append(Loc.F(lang, "status.mode", ModeName(mode, lang)));
            return sb.ToString();
        }

        public static string Inventory(Character c)
        {
            return Inventory(c, c.Lang);
        }

        public static string Inventory(Character c, string lang)
        {
            if (c.Inventory.Count == 0)
            {
                return Loc.T(lang, "inv.empty");
            }

            var sb = new StringBuilder();
            sb.AppendLine(Loc.T(lang, "inv.title"));
            for (var i = 0; i < c.Inventory.Count; i++)
            {
                var item = c.Inventory[i];
                var id = EntityLabel.ItemId(item);
                var same = c.Inventory.Count(other => string.Equals(EntityLabel.ItemId(other), id, StringComparison.OrdinalIgnoreCase));
                var index = 0;
                for (var j = 0; j <= i; j++)
                {
                    if (string.Equals(EntityLabel.ItemId(c.Inventory[j]), id, StringComparison.OrdinalIgnoreCase))
                    {
                        index++;
                    }
                }

                sb.Append(i + 1).Append(". ").AppendLine(EntityLabel.Item(item, lang, index, same));
            }

            return sb.ToString().TrimEnd();
        }

        public static string ModeName(ControlMode mode)
        {
            return ModeName(mode, "en");
        }

        public static string ModeName(ControlMode mode, string lang)
        {
            switch (mode)
            {
                case ControlMode.LocalAuto: return Loc.T(lang, "mode.auto");
                case ControlMode.AiByok: return Loc.T(lang, "mode.ai");
                default: return Loc.T(lang, "mode.manual");
            }
        }

        public static string MiniMap(GameWorld world, PlayerState player, IEnumerable<PlayerState> occupants, string lang)
        {
            var mapId = world.CurrentMapId(player);
            int width;
            int height;
            if (player.Character.Area == AreaKind.Dungeon)
            {
                width = world.Map.Width;
                height = world.Map.Height;
            }
            else
            {
                var area = world.CurrentAreaMap(player);
                width = area.Width;
                height = area.Height;
            }

            var sb = new StringBuilder();
            sb.AppendLine(Loc.F(lang, "map.title", mapId, Loc.DirectionName(lang, player.Character.Facing), player.Character.X, player.Character.Y));
            var occ = new Dictionary<string, int>();
            foreach (var p in occupants)
            {
                if (!p.Online || !string.Equals(world.CurrentMapId(p), mapId, StringComparison.Ordinal))
                {
                    continue;
                }

                var key = MapIds.TileKey(p.Character.X, p.Character.Y);
                int n;
                occ.TryGetValue(key, out n);
                occ[key] = n + 1;
            }

            var details = new List<string>();
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var isSelf = player.Character.X == x && player.Character.Y == y;
                    if (isSelf || player.Explored.Contains(MapIds.ExploreKey(mapId, x, y)))
                    {
                        var detail = world.MapEntitiesLine(player, x, y, lang, occupants);
                        if (detail.Length > 0) details.Add(detail);
                    }

                    if (isSelf)
                    {
                        sb.Append(ColorMarkup.Wrap("map.self", FacingGlyph(player.Character.Facing).ToString()));
                        continue;
                    }

                    if (!player.Explored.Contains(MapIds.ExploreKey(mapId, x, y)))
                    {
                        sb.Append(' ');
                        continue;
                    }

                    var key = MapIds.TileKey(x, y);
                    var glyph = GlyphAt(world, player, x, y);
                    var dungeon = player.Character.Area == AreaKind.Dungeon;
                    var monsters = dungeon ? world.Map[x, y].HasMonsters : world.AreaMonstersAt(mapId, x, y).Count > 0;
                    var npcs = dungeon ? world.Map[x, y].Npcs.Count > 0 : world.AreaNpcsAt(mapId, x, y).Count > 0;
                    var chests = dungeon ? world.Map[x, y].HasUnopenedChest : world.AreaChestsAt(mapId, x, y).Count > 0;
                    if (glyph == '#') sb.Append(glyph);
                    else if (monsters) sb.Append(ColorMarkup.Wrap("map.monster", "!"));
                    else if (npcs) sb.Append(ColorMarkup.Wrap("map.npc", "N"));
                    else if (occ.ContainsKey(key)) sb.Append(ColorMarkup.Wrap("map.player", "@"));
                    else if (chests) sb.Append(ColorMarkup.Wrap("map.chest", "C"));
                    else sb.Append(glyph);
                }

                sb.AppendLine();
            }

            sb.Append(Loc.T(lang, player.Character.Area == AreaKind.Dungeon ? "map.legend" : "map.legend.area"));
            if (details.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine(Loc.T(lang, "map.entities"));
                sb.Append(string.Join(Environment.NewLine, details));
            }
            return sb.ToString();
        }

        private static char GlyphAt(GameWorld world, PlayerState player, int x, int y)
        {
            if (player.Character.Area == AreaKind.Dungeon)
            {
                var tile = world.Map[x, y];
                if (!tile.Walkable)
                {
                    return '#';
                }

                if (tile.HasMonsters)
                {
                    return '!';
                }

                if (tile.HasUnopenedChest)
                {
                    return 'C';
                }

                if (tile.Kind == TileKind.Start)
                {
                    return 'S';
                }

                if (tile.Kind == TileKind.Exit)
                {
                    return 'E';
                }

                return '.';
            }

            return AreaMap.Glyph(world.CurrentAreaMap(player)[x, y]);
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
