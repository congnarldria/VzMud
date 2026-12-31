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
            SyncMapPosition(player);
            Reveal(player);
            result.Add(player.Name, TextRenderer.MiniMap(this, player, _state.Players.Values, Lang(player)));
        }

        private void HandleSay(CommandResult result, PlayerState player, string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.sayWhat"));
                return;
            }

            foreach (var other in OnlinePlayers())
            {
                if (!SamePlace(other, player))
                {
                    continue;
                }

                result.Add(other.Name, Loc.F(Lang(other), "ok.say", player.Name, text.Trim()));
            }
        }

        private void HandleGo(CommandResult result, PlayerState player, ActionCommand command)
        {
            var token = (command.DirToken ?? "").ToLowerInvariant();
            if (token == "u" || token == "d")
            {
                HandleVertical(result, player, token == "u");
                return;
            }

            if (command.Compass.HasValue)
            {
                HandleMove(result, player, command.Compass.Value, true);
                return;
            }

            HandleDelta(result, player, command.Dx, command.Dy, token);
        }

        private void HandleVertical(CommandResult result, PlayerState player, bool up)
        {
            if (RefuseIfFightingMove(result, player))
            {
                return;
            }

            if (up && player.Character.Area == AreaKind.Dungeon)
            {
                var tile = Map[player.Character.X, player.Character.Y];
                if (tile.Kind == TileKind.Start || tile.Kind == TileKind.Exit)
                {
                    LeaveDungeon(result, player);
                    return;
                }
            }

            if (!up && player.Character.Area == AreaKind.Town &&
                (player.Character.TownRoom == TownRoom.DungeonGate || player.Character.TownRoom == TownRoom.Square))
            {
                EnterDungeon(result, player);
                return;
            }

            result.Add(player.Name, Loc.T(Lang(player), "error.noVertical"));
            result.Ok = false;
        }

        private void HandleMove(CommandResult result, PlayerState player, Direction direction, bool updateFacing)
        {
            int dx, dy;
            Directions.Offset(direction, out dx, out dy);
            HandleDelta(result, player, dx, dy, Directions.ToGlyph(direction).ToLowerInvariant(), updateFacing, direction);
        }

        private void HandleDelta(CommandResult result, PlayerState player, int dx, int dy, string dirToken)
        {
            Direction facing = player.Character.Facing;
            var updateFacing = false;
            if (dx == 0 && dy == -1) { facing = Direction.North; updateFacing = true; }
            else if (dx == 0 && dy == 1) { facing = Direction.South; updateFacing = true; }
            else if (dx == 1 && dy == 0) { facing = Direction.East; updateFacing = true; }
            else if (dx == -1 && dy == 0) { facing = Direction.West; updateFacing = true; }
            HandleDelta(result, player, dx, dy, dirToken, updateFacing, facing);
        }

        private void HandleDelta(
            CommandResult result,
            PlayerState player,
            int dx,
            int dy,
            string dirToken,
            bool updateFacing,
            Direction facing)
        {
            if (RefuseIfFightingMove(result, player))
            {
                return;
            }

            if (!CanLeadExploration(player) && player.PartyId != null)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.notLeaderMove"));
                result.Ok = false;
                return;
            }

            if (player.Character.Area == AreaKind.Town)
            {
                if (Math.Abs(dx) + Math.Abs(dy) != 1)
                {
                    result.Add(player.Name, Loc.T(Lang(player), "error.noTownExit"));
                    result.Ok = false;
                    return;
                }

                MoveTown(result, player, facing);
                return;
            }

            var members = PartyMembers(player).Where(p => p.Online).ToList();
            var nx = player.Character.X + dx;
            var ny = player.Character.Y + dy;
            if (!Map.Walkable(nx, ny))
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.wall"));
                result.Ok = false;
                return;
            }

            var destCount = CountOnTile(nx, ny);
            var staying = members.Count(m => m.Character.X == nx && m.Character.Y == ny);
            if (destCount - staying + members.Count > DungeonMap.MaxOccupantsPerTile)
            {
                result.Add(player.Name, Loc.F(Lang(player), "error.tileFull", DungeonMap.MaxOccupantsPerTile));
                result.Ok = false;
                return;
            }

            var fromX = player.Character.X;
            var fromY = player.Character.Y;
            foreach (var m in members)
            {
                m.Character.X = nx;
                m.Character.Y = ny;
                if (updateFacing)
                {
                    m.Character.Facing = facing;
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

            var dirName = string.IsNullOrEmpty(dirToken) ? facing.ToString().ToLowerInvariant() : dirToken;
            foreach (var m in members)
            {
                result.Add(m.Name, Loc.F(Lang(m), "ok.moved", dirName));
                AppendLook(result, m);
            }

            MoveFollowers(result, members, fromX, fromY, nx, ny);

            if (tile.HasMonsters && ShouldAggro(tile))
            {
                StartMonsterBattle(result, members, tile);
            }
        }

        private void TurnParty(CommandResult result, PlayerState player, Direction facing)
        {
            if (!CanLeadExploration(player) && player.PartyId != null)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.notLeaderTurn"));
                result.Ok = false;
                return;
            }

            foreach (var m in PartyMembers(player))
            {
                m.Character.Facing = facing;
                result.Add(m.Name, Loc.F(Lang(m), "ok.turned", Loc.DirectionName(Lang(m), facing)));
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
                result.Add(player.Name, Loc.T(Lang(player), "error.noTownExit"));
                result.Ok = false;
                return;
            }

            var members = PartyMembers(player).Where(p => p.Online).ToList();
            foreach (var m in members)
            {
                m.Character.TownRoom = next;
                m.Character.Facing = direction;
                SyncMapPosition(m);
                Reveal(m);
                result.Add(m.Name, Loc.F(Lang(m), "ok.arrived", TownName(m, next)));
                AppendLook(result, m);
            }

            MoveTownFollowers(result, members, next);
        }

        private void EnterDungeon(CommandResult result, PlayerState player)
        {
            if (player.Character.Area == AreaKind.Dungeon)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.alreadyDungeon"));
                return;
            }

            if (player.Character.TownRoom != TownRoom.DungeonGate && player.Character.TownRoom != TownRoom.Square)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.needGate"));
                result.Ok = false;
                return;
            }

            if (!CanLeadExploration(player) && player.PartyId != null)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.notLeaderEnter"));
                result.Ok = false;
                return;
            }

            var members = PartyMembers(player).Where(p => p.Online).ToList();
            if (CountOnTile(Map.StartX, Map.StartY) + members.Count > DungeonMap.MaxOccupantsPerTile)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.gateCrowded"));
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
                result.Add(m.Name, Loc.T(Lang(m), "ok.enterDungeon"));
                AppendLook(result, m);
            }
        }

        private void LeaveDungeon(CommandResult result, PlayerState player)
        {
            if (player.Character.Area != AreaKind.Dungeon)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.alreadyTown"));
                return;
            }

            var tile = Map[player.Character.X, player.Character.Y];
            if (tile.Kind != TileKind.Start && tile.Kind != TileKind.Exit)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.leaveOnlyExit"));
                result.Ok = false;
                return;
            }

            if (!CanLeadExploration(player) && player.PartyId != null)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.notLeaderLeave"));
                result.Ok = false;
                return;
            }

            foreach (var m in PartyMembers(player).Where(p => p.Online))
            {
                m.Character.Area = AreaKind.Town;
                m.Character.TownRoom = TownRoom.DungeonGate;
                SyncMapPosition(m);
                Reveal(m);
                result.Add(m.Name, Loc.T(Lang(m), "ok.leaveDungeon"));
                AppendLook(result, m);
            }
        }

        private void OpenChest(CommandResult result, PlayerState player)
        {
            if (player.Character.Area != AreaKind.Dungeon)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.noChestHere"));
                return;
            }

            var tile = Map[player.Character.X, player.Character.Y];
            if (tile.Kind != TileKind.Chest || tile.ChestOpened)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.noChest"));
                result.Ok = false;
                return;
            }

            tile.ChestOpened = true;
            var gold = 8 + _state.Rng.Next(10) + tile.Depth * 3;
            tile.GroundGold += gold;
            tile.GroundItems.Add(LootGenerator.RollDrop(_state.Rng, tile.Depth));
            result.Add(player.Name, Loc.T(Lang(player), "ok.chest"), MessageScope.Tile);
        }

        private void Pickup(CommandResult result, PlayerState player, string argument)
        {
            var ground = CollectLootItems(player);
            var gold = CollectLootGold(player);
            if (ground.Count == 0 && gold <= 0)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.nothingGround"));
                result.Ok = false;
                return;
            }

            var wantAll = string.IsNullOrWhiteSpace(argument) ||
                          string.Equals(argument.Trim(), "all", StringComparison.OrdinalIgnoreCase);

            if (gold > 0 && (wantAll || string.Equals(argument.Trim(), "gold", StringComparison.OrdinalIgnoreCase)))
            {
                player.Character.Gold += gold;
                result.Add(player.Name, Loc.F(Lang(player), "ok.gold", gold));
                TakeLootGold(player);
                gold = 0;
            }

            if (!wantAll)
            {
                if (string.Equals((argument ?? "").Trim(), "gold", StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                var match = TargetResolver.Resolve(ground, TargetResolver.ItemIds, argument, Lang(player));
                if (!match.Success)
                {
                    result.Add(player.Name, match.Error);
                    result.Ok = false;
                    return;
                }

                var item = match.Value!;
                RemoveLootItem(player, item);
                LootGenerator.ClampToDepth(item);
                player.Character.Inventory.Add(item);
                result.Add(player.Name, Loc.F(Lang(player), "ok.item", item.Describe(Lang(player))));
                return;
            }

            foreach (var item in ground.ToList())
            {
                RemoveLootItem(player, item);
                LootGenerator.ClampToDepth(item);
                player.Character.Inventory.Add(item);
                result.Add(player.Name, Loc.F(Lang(player), "ok.item", item.Describe(Lang(player))));
            }
        }

        private void Equip(CommandResult result, PlayerState player, string argument)
        {
            var match = TargetResolver.Resolve(player.Character.Inventory, TargetResolver.ItemIds, argument, Lang(player));
            if (!match.Success)
            {
                result.Add(player.Name, string.IsNullOrWhiteSpace(argument) ? Loc.T(Lang(player), "error.noEquip") : match.Error);
                result.Ok = false;
                return;
            }

            var item = match.Value!;
            LootGenerator.ClampToDepth(item);
            if (item.Kind == ItemKind.Weapon)
            {
                if (!TryCombatCooldown(result, player, false))
                {
                    return;
                }

                player.Character.Weapon = item;
                SyncBattleGear(player);
                result.Add(player.Name, Loc.F(Lang(player), "ok.wield", item.Name));
            }
            else if (item.Kind == ItemKind.Armor)
            {
                if (!TryCombatCooldown(result, player, false))
                {
                    return;
                }

                player.Character.Armor = item;
                SyncBattleGear(player);
                result.Add(player.Name, Loc.F(Lang(player), "ok.wear", item.Name));
            }
            else
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.notEquip"));
                result.Ok = false;
            }
        }

        private void UseItem(CommandResult result, PlayerState player, string argument)
        {
            var query = string.IsNullOrWhiteSpace(argument) ? "potion" : argument;
            if (query.Contains("藥水") || query.Contains("药水"))
            {
                query = "potion";
            }

            var potions = player.Character.Inventory.Where(i => i.Kind == ItemKind.Potion).ToList();
            var match = TargetResolver.Resolve(potions.Count > 0 ? potions : player.Character.Inventory, TargetResolver.ItemIds, query, Lang(player));
            if (!match.Success || match.Value == null || match.Value.Kind != ItemKind.Potion)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.noPotion"));
                result.Ok = false;
                return;
            }

            var item = match.Value;
            if (!TryCombatCooldown(result, player, true))
            {
                return;
            }

            player.Character.Inventory.Remove(item);
            var before = player.Character.Hp;
            player.Character.Hp = Math.Min(player.Character.MaxHp, player.Character.Hp + item.HealAmount);
            if (player.BattleId != null && _state.Battles.ContainsKey(player.BattleId))
            {
                var unit = _state.Battles[player.BattleId].FindUnit(player.Name);
                if (unit != null)
                {
                    unit.Hp = player.Character.Hp;
                }
            }

            result.Add(player.Name, Loc.F(Lang(player), "ok.potion", item.Name, before, player.Character.Hp));
        }

        private void Rest(CommandResult result, PlayerState player)
        {
            if (RefuseIfFightingMove(result, player))
            {
                return;
            }

            if (player.Character.Area != AreaKind.Town || player.Character.TownRoom != TownRoom.Tavern)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.restTavern"));
                result.Ok = false;
                return;
            }

            player.Character.Hp = player.Character.MaxHp;
            result.Add(player.Name, Loc.T(Lang(player), "ok.rest"));
        }

        private void Buy(CommandResult result, PlayerState player, string argument)
        {
            if (player.Character.Area != AreaKind.Town || player.Character.TownRoom != TownRoom.Tavern)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.shopTavern"));
                result.Ok = false;
                return;
            }

            var itemId = "potion";
            var price = PotionPrice;
            if (Content.Shop.Count > 0)
            {
                var goods = Content.Shop.Select(e => CreateShopItem(e.ItemId, player)).ToList();
                if (!string.IsNullOrWhiteSpace(argument) &&
                    !string.Equals(argument.Trim(), "藥水", StringComparison.OrdinalIgnoreCase))
                {
                    var match = TargetResolver.Resolve(goods, TargetResolver.ItemIds, argument, Lang(player));
                    if (!match.Success || match.Value == null)
                    {
                        result.Add(player.Name, Loc.T(Lang(player), "error.noSuchGood"));
                        result.Ok = false;
                        return;
                    }

                    itemId = match.Value.ShortId;
                }
                else
                {
                    itemId = Content.Shop[0].ItemId;
                }

                var entry = Content.Shop.First(e => string.Equals(e.ItemId, itemId, StringComparison.OrdinalIgnoreCase));
                price = entry.Price;
            }
            else if (!string.IsNullOrWhiteSpace(argument))
            {
                var goods = new List<Item> { LootGenerator.CreatePotion(Math.Max(1, player.Character.DeepestDepth)) };
                var match = TargetResolver.Resolve(goods, TargetResolver.ItemIds, argument, Lang(player));
                if (!match.Success)
                {
                    result.Add(player.Name, Loc.T(Lang(player), "error.noSuchGood"));
                    result.Ok = false;
                    return;
                }
            }

            if (player.Character.Gold < price)
            {
                result.Add(player.Name, Loc.F(Lang(player), "error.noGold", price));
                result.Ok = false;
                return;
            }

            player.Character.Gold -= price;
            var bought = CreateShopItem(itemId, player);
            player.Character.Inventory.Add(bought);
            result.Add(player.Name, Loc.F(Lang(player), "ok.bought", bought.Describe(Lang(player)), player.Character.Gold));
        }

        private Item CreateShopItem(string itemId, PlayerState player)
        {
            var template = Content.FindItem(itemId);
            if (template == null || string.Equals(template.Kind, "potion", StringComparison.OrdinalIgnoreCase))
            {
                var potion = LootGenerator.CreatePotion(Math.Max(1, player.Character.DeepestDepth));
                if (template != null && !string.IsNullOrWhiteSpace(template.Name))
                {
                    potion.Name = template.Name;
                    potion.ShortId = template.Id;
                    if (template.HealAmount > 0)
                    {
                        potion.HealAmount = template.HealAmount;
                    }
                }

                return potion;
            }

            var kind = ItemKind.Weapon;
            if (string.Equals(template.Kind, "armor", StringComparison.OrdinalIgnoreCase))
            {
                kind = ItemKind.Armor;
            }

            return new Item
            {
                Name = template.Name,
                ShortId = template.Id,
                Kind = kind,
                AtkBonus = template.AtkBonus,
                DefBonus = template.DefBonus,
                HealAmount = template.HealAmount,
                Depth = Math.Max(1, player.Character.DeepestDepth),
                Source = "shop"
            };
        }

        private void SetMode(CommandResult result, PlayerState player, ControlMode mode)
        {
            player.Character.Mode = mode;
            if (mode == ControlMode.AiByok && AiProvider == null)
            {
                result.Add(player.Name, Loc.T(Lang(player), "ok.aiFallbackHint"));
            }

            result.Add(player.Name, Loc.F(Lang(player), "ok.mode", TextRenderer.ModeName(mode, Lang(player))));
        }

        private void HandleLook(CommandResult result, PlayerState player, string argument)
        {
            if (string.IsNullOrWhiteSpace(argument))
            {
                AppendLook(result, player);
                return;
            }

            result.Add(player.Name, DescribeTarget(player, argument));
        }

        private void AppendLook(CommandResult result, PlayerState player)
        {
            result.Add(player.Name, DescribePlace(player));
        }

        private string DescribePlace(PlayerState player)
        {
            var c = player.Character;
            var lang = Lang(player);
            var sb = new StringBuilder();
            if (player.BattleId != null && _state.Battles.ContainsKey(player.BattleId))
            {
                sb.AppendLine(BattleEngine.Render(_state.Battles[player.BattleId], lang));
                sb.Append(Loc.T(lang, "look.battleHint"));
                return sb.ToString();
            }

            Reveal(player);
            if (c.Area == AreaKind.Town)
            {
                sb.AppendLine(ColorMarkup.Wrap("title", Loc.F(lang, "look.town", TownNameLive(player, c.TownRoom), TownDescriptionLive(player, c.TownRoom), ColorMarkup.Wrap("exit", TownExitsLive(player, c.TownRoom)))));
                var npcs = NpcsHere(player);
                if (npcs.Count > 0)
                {
                    sb.AppendLine(Loc.F(lang, "look.npcs", EntityLabel.JoinCreatures(npcs, lang)));
                }

                var people = PeopleHere(player);
                if (people.Count > 0)
                {
                    sb.AppendLine(Loc.F(lang, "look.people", string.Join(", ", people.Select(EntityLabel.Player))));
                }

                AppendGround(sb, player);
                return sb.ToString().TrimEnd();
            }

            var tile = Map[c.X, c.Y];
            sb.AppendLine(ColorMarkup.Wrap("title", Loc.F(lang, "look.dungeon", c.X, c.Y, tile.Depth, Loc.DirectionName(lang, c.Facing))));
            sb.AppendLine(TileDescription(player, tile));
            var exits = Map.Exits(c.X, c.Y).Select(d => Loc.DirectionName(lang, d));
            sb.AppendLine(Loc.F(lang, "look.exits", ColorMarkup.Wrap("exit", string.Join(", ", exits))));
            if (tile.HasMonsters)
            {
                sb.AppendLine(Loc.F(lang, "look.monsters", EntityLabel.JoinCreatures(tile.Monsters, lang)));
            }

            if (tile.Npcs.Count > 0)
            {
                sb.AppendLine(Loc.F(lang, "look.npcs", EntityLabel.JoinCreatures(tile.Npcs, lang)));
            }

            if (tile.Kind == TileKind.Chest && !tile.ChestOpened)
            {
                sb.AppendLine(Loc.T(lang, "look.chest"));
            }

            AppendCorpses(sb, player);
            AppendGround(sb, player);

            var here = PeopleHere(player);
            if (here.Count > 0)
            {
                sb.AppendLine(Loc.F(lang, "look.people", string.Join(", ", here.Select(EntityLabel.Player))));
            }

            sb.Append(Loc.F(lang, "look.party", PartyMembers(player).Count, CountOnTile(c.X, c.Y), DungeonMap.MaxOccupantsPerTile));
            return sb.ToString();
        }

        private void AppendGround(StringBuilder sb, PlayerState player)
        {
            List<Item> ground;
            int gold;
            if (!TryGround(player, out ground, out gold))
            {
                return;
            }

            if (gold <= 0 && ground.Count == 0)
            {
                return;
            }

            var bits = new List<string>();
            if (gold > 0)
            {
                bits.Add(Loc.F(Lang(player), "look.gold", gold));
            }

            if (ground.Count > 0)
            {
                bits.Add(EntityLabel.JoinItems(ground, Lang(player)));
            }

            sb.AppendLine(Loc.F(Lang(player), "look.ground", string.Join(", ", bits)));
        }

        private string DescribeTarget(PlayerState player, string argument)
        {
            var lang = Lang(player);
            if (player.BattleId != null && _state.Battles.ContainsKey(player.BattleId))
            {
                var battle = _state.Battles[player.BattleId];
                var units = battle.Units.Where(u => u.Alive).ToList();
                var unitMatch = TargetResolver.Resolve(units, TargetResolver.UnitIds, argument, lang);
                if (unitMatch.Success && unitMatch.Value != null)
                {
                    var u = unitMatch.Value;
                    return ColorMarkup.Strip(BattleEngine.Display(u, lang)) + " HP " + u.Hp + "/" + u.MaxHp;
                }
            }

            var people = OnlinePlayers().Where(p => SamePlace(p, player)).ToList();
            var person = TargetResolver.Resolve(people, TargetResolver.PlayerIds, argument, lang);
            if (person.Success && person.Value != null)
            {
                var t = person.Value;
                return EntityLabel.Player(t.Name) + "  HP " + t.Character.Hp + "/" + t.Character.MaxHp;
            }

            if (player.Character.Area == AreaKind.Dungeon)
            {
                var tile = Map[player.Character.X, player.Character.Y];
                var monster = TargetResolver.Resolve(tile.Monsters, TargetResolver.MonsterIds, argument, lang);
                if (monster.Success && monster.Value != null)
                {
                    return ColorMarkup.Strip(EntityLabel.Creature(monster.Value, lang, 1, 1)) + "  HP " + monster.Value.Hp + "/" + monster.Value.MaxHp;
                }
            }

            if (player.Character.Area == AreaKind.Dungeon)
            {
                var corpses = Map[player.Character.X, player.Character.Y].Corpses;
                var corpse = TargetResolver.Resolve(corpses, TargetResolver.CorpseIds, argument, lang);
                if (corpse.Success && corpse.Value != null)
                {
                    var bits = new List<string>();
                    if (corpse.Value.Gold > 0)
                    {
                        bits.Add(Loc.F(lang, "look.gold", corpse.Value.Gold));
                    }

                    if (corpse.Value.Items.Count > 0)
                    {
                        bits.Add(ColorMarkup.Strip(EntityLabel.JoinItems(corpse.Value.Items, lang)));
                    }

                    var body = ColorMarkup.Strip(EntityLabel.Corpse(corpse.Value, lang, 1, 1));
                    return bits.Count == 0 ? body : body + "  " + string.Join(", ", bits);
                }
            }

            var lootItems = CollectLootItems(player);
            var loot = TargetResolver.Resolve(lootItems, TargetResolver.ItemIds, argument, lang);
            if (loot.Success && loot.Value != null)
            {
                return ColorMarkup.Strip(EntityLabel.Item(loot.Value, lang, 1, 1));
            }

            var inv = TargetResolver.Resolve(player.Character.Inventory, TargetResolver.ItemIds, argument, lang);
            if (inv.Success && inv.Value != null)
            {
                return ColorMarkup.Strip(EntityLabel.Item(inv.Value, lang, 1, 1));
            }

            if (person.MatchCount == 0 && !string.IsNullOrEmpty(person.Error) && person.Error.Contains(argument.Trim().Split(' ')[0]))
            {
                // Fall through to a generic miss if nothing matched.
            }

            string prefix;
            int index;
            TargetResolver.ParseArgument(argument, out prefix, out index);
            if (index != 1 || person.MatchCount > 0)
            {
                return person.Error;
            }

            return Loc.F(lang, "error.noMatch", argument.Trim());
        }

        private string TileDescription(PlayerState player, DungeonTile tile)
        {
            var over = FindRoomOverride(player);
            if (over != null && !string.IsNullOrWhiteSpace(over.Description) &&
                (over.Custom || !Loc.IsChinese(Lang(player))))
            {
                var custom = over.Description!;
                if (tile.HasMonsters)
                {
                    custom += Loc.T(Lang(player), "tile.monsters");
                }

                return custom;
            }

            var lang = Lang(player);
            string text;
            switch (tile.Kind)
            {
                case TileKind.Start: text = Loc.T(lang, "tile.start"); break;
                case TileKind.Exit: text = Loc.T(lang, "tile.exit"); break;
                case TileKind.Chest: text = Loc.T(lang, "tile.chest"); break;
                case TileKind.Wall: text = Loc.T(lang, "tile.wall"); break;
                default:
                    if (tile.Depth <= 1) text = Loc.F(lang, "tile.floor1", tile.X, tile.Y);
                    else if (tile.Depth == 2) text = Loc.F(lang, "tile.floor2", tile.X, tile.Y);
                    else text = Loc.F(lang, "tile.floor3", tile.X, tile.Y);
                    break;
            }

            if (tile.HasMonsters)
            {
                text += Loc.T(lang, "tile.monsters");
            }

            return text;
        }

        private List<string> PeopleHere(PlayerState player)
        {
            return _state.Players.Values
                .Where(p => p.Online && !string.Equals(p.Name, player.Name, StringComparison.OrdinalIgnoreCase) && SamePlace(p, player))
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
            return _state.Players.Values.Count(p =>
                p.Online && p.Character.Area == AreaKind.Dungeon && p.Character.X == x && p.Character.Y == y);
        }

        private void Reveal(PlayerState player)
        {
            SyncMapPosition(player);
            var mapId = CurrentMapId(player);
            var cx = player.Character.X;
            var cy = player.Character.Y;
            int width;
            int height;
            CurrentMapSize(player, out width, out height);
            for (var y = cy - 2; y <= cy + 2; y++)
            {
                for (var x = cx - 2; x <= cx + 2; x++)
                {
                    if (x >= 0 && y >= 0 && x < width && y < height && Directions.Manhattan(cx, cy, x, y) <= 2)
                    {
                        player.Explored.Add(MapIds.ExploreKey(mapId, x, y));
                    }
                }
            }
        }

        private bool TryGround(PlayerState player, out List<Item> items, out int gold)
        {
            items = new List<Item>();
            gold = 0;
            if (player.Character.Area == AreaKind.Dungeon)
            {
                var tile = Map[player.Character.X, player.Character.Y];
                items = tile.GroundItems;
                gold = tile.GroundGold;
                return true;
            }

            items = _state.TownGround[player.Character.TownRoom];
            gold = _state.TownGold[player.Character.TownRoom];
            return true;
        }

        private void SetGroundGold(PlayerState player, int gold)
        {
            if (player.Character.Area == AreaKind.Dungeon)
            {
                Map[player.Character.X, player.Character.Y].GroundGold = gold;
            }
            else
            {
                _state.TownGold[player.Character.TownRoom] = gold;
            }
        }

        private static string TownName(PlayerState player, TownRoom room)
        {
            switch (room)
            {
                case TownRoom.Tavern: return Loc.T(Lang(player), "town.tavern");
                case TownRoom.DungeonGate: return Loc.T(Lang(player), "town.gate");
                case TownRoom.Arena: return Loc.T(Lang(player), "town.arena");
                default: return Loc.T(Lang(player), "town.square");
            }
        }

        private static string TownDescription(PlayerState player, TownRoom room)
        {
            switch (room)
            {
                case TownRoom.Tavern: return Loc.T(Lang(player), "town.tavern.desc");
                case TownRoom.DungeonGate: return Loc.T(Lang(player), "town.gate.desc");
                case TownRoom.Arena: return Loc.T(Lang(player), "town.arena.desc");
                default: return Loc.T(Lang(player), "town.square.desc");
            }
        }

        private static string TownExits(PlayerState player, TownRoom room)
        {
            switch (room)
            {
                case TownRoom.Tavern: return Loc.T(Lang(player), "town.tavern.exits");
                case TownRoom.DungeonGate: return Loc.T(Lang(player), "town.gate.exits");
                case TownRoom.Arena: return Loc.T(Lang(player), "town.arena.exits");
                default: return Loc.T(Lang(player), "town.square.exits");
            }
        }
    }
}
