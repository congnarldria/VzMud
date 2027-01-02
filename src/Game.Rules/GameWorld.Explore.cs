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
                result.Messages[result.Messages.Count - 1].MarkFilterable(player.Name);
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

            if (!up && player.Character.Area == AreaKind.Town && IsTownDungeonStairs(player.Character))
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
                MoveTownGrid(result, player, dx, dy, facing, updateFacing);
                return;
            }

            var members = PartyMembers(player).Where(p => p.Online).ToList();
            if (TryTraverseSecretPassage(result, player, facing)) return;
            var nx = player.Character.X + dx;
            var ny = player.Character.Y + dy;
            if (!CheckEdgePassable(result, player, player.Character.X, player.Character.Y, facing, out _))
            {
                return;
            }
            if (!Map.Walkable(nx, ny) || IsTileBlockedByWall(nx, ny))
            {
                HandleWallTurnOrBump(result, player, facing);
                return;
            }

            var isUnlimited = IsUnlimitedOccupancy("dungeon:1", nx, ny);
            var destSettled = CountSettledOnDungeonTile(nx, ny);
            var staying = members.Count(m => m.Character.X == nx && m.Character.Y == ny && CountsTowardOccupancy(m));
            var tileCap = Math.Max(1, _state.Content.World?.MaxPlayersPerTile ?? 10);
            var enteringPassingThrough = !isUnlimited && (destSettled - staying + members.Count > tileCap);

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
                if (enteringPassingThrough)
                {
                    m.PassingThrough = true;
                    m.PassingThroughSinceMs = _state.Clock.NowMs;
                    m.PassingThroughFromX = fromX;
                    m.PassingThroughFromY = fromY;
                    var ptLang = Lang(m);
                    result.Add(m.Name, Loc.IsChinese(ptLang)
                        ? "此格人數已滿，你只能短暫路過（短時間內須移動，無法戰鬥或拾取）。"
                        : "This tile is full — you are passing through (move on shortly; combat and looting are disabled).");
                }
                else
                {
                    ClearPassingThrough(m);
                }

                Reveal(m);
                RecordTileTrace(fromX, fromY, "player", m.Character.ClassId, facing, members.Count, m.Character.Hp < m.Character.MaxHp, m.Character.Level, m.Character.FactionId);
                SyncCompanionsWithOwner(m);
                TriggerStatesOnEnter(result, m, fromX, fromY, facing, nx, ny);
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
                PulseSkills(result, m, "onRoomEnter");
                AppendLook(result, m);
            }

            MoveFollowers(result, members, fromX, fromY, nx, ny);

            if (tile.HasMonsters && ShouldAggro(tile))
            {
                StartMonsterBattle(result, members, tile);
            }
        }

        private void HandleTurnAround(CommandResult result, PlayerState player)
        {
            TurnParty(result, player, Directions.Opposite(player.Character.Facing));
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
                else if (direction == Direction.West) { next = TownRoom.Hall; moved = true; }
            }
            else if (room == TownRoom.Tavern && direction == Direction.South)
            {
                next = TownRoom.Square; moved = true;
            }
            else if (room == TownRoom.Tavern && direction == Direction.East)
            {
                next = TownRoom.Temple; moved = true;
            }
            else if (room == TownRoom.DungeonGate && direction == Direction.West)
            {
                next = TownRoom.Square; moved = true;
            }
            else if (room == TownRoom.DungeonGate && direction == Direction.South)
            {
                next = TownRoom.Tower; moved = true;
            }
            else if (room == TownRoom.Arena && direction == Direction.North)
            {
                next = TownRoom.Square; moved = true;
            }
            else if (room == TownRoom.Arena && direction == Direction.West)
            {
                next = TownRoom.Alley; moved = true;
            }
            else if (room == TownRoom.Arena && direction == Direction.East)
            {
                next = TownRoom.Lodge; moved = true;
            }
            else if (room == TownRoom.Hall && direction == Direction.East)
            {
                next = TownRoom.Square; moved = true;
            }
            else if (room == TownRoom.Tower && direction == Direction.North)
            {
                next = TownRoom.DungeonGate; moved = true;
            }
            else if (room == TownRoom.Alley && direction == Direction.East)
            {
                next = TownRoom.Arena; moved = true;
            }
            else if (room == TownRoom.Lodge && direction == Direction.West)
            {
                next = TownRoom.Arena; moved = true;
            }
            else if (room == TownRoom.Temple && direction == Direction.West)
            {
                next = TownRoom.Tavern; moved = true;
            }
            else if (room == TownRoom.Temple && direction == Direction.East)
            {
                next = TownRoom.Stage; moved = true;
            }
            else if (room == TownRoom.Stage && direction == Direction.West)
            {
                next = TownRoom.Temple; moved = true;
            }

            if (!moved)
            {
                player.BumpSerial++;
                result.Add(player.Name, Loc.T(Lang(player), "error.noTownExit"));
                result.Ok = false;
                return;
            }

            var members = PartyMembers(player).Where(p => p.Online).ToList();
            foreach (var m in members)
            {
                RecordBuildingMove(m.Character, next);
                m.Character.TownRoom = next;
                m.Character.Facing = direction;
                SyncMapPosition(m);
                Reveal(m);
                result.Add(m.Name, Loc.F(Lang(m), "ok.arrived", TownName(m, next)));
                PulseSkills(result, m, "onRoomEnter");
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
            var enterCap = Math.Max(1, _state.Content.World?.MaxPlayersPerTile ?? 10);
            if (!IsUnlimitedOccupancy("dungeon:1", Map.StartX, Map.StartY) && CountSettledOnDungeonTile(Map.StartX, Map.StartY) + members.Count > enterCap)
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

        private void Pickup(CommandResult result, PlayerState player, string argument)
        {
            string itemPart;
            string containerPart;
            if (TryParseFromContainer(argument, out itemPart, out containerPart))
            {
                PickupFromChest(result, player, itemPart, containerPart);
                return;
            }

            if (ArgumentNamesChest(player, argument) &&
                !string.Equals((argument ?? "").Trim(), "all", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals((argument ?? "").Trim(), "gold", StringComparison.OrdinalIgnoreCase))
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.chestFixed"));
                result.Ok = false;
                return;
            }

            var ground = CollectLootItems(player);
            var gold = CollectLootGold(player);
            if (ground.Count == 0 && gold <= 0)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.nothingGround"));
                result.Ok = false;
                return;
            }

            TakeLoot(result, player, argument, ground, gold, true);
        }

        private void PickupFromChest(CommandResult result, PlayerState player, string itemPart, string containerPart)
        {
            var chests = ChestsHere(player);
            var match = TargetResolver.Resolve(chests, TargetResolver.ChestIds, containerPart, Lang(player));
            if (!match.Success || match.Value == null)
            {
                result.Add(player.Name, string.IsNullOrWhiteSpace(containerPart) ? Loc.T(Lang(player), "error.needContainer") : match.Error);
                result.Ok = false;
                return;
            }

            var chest = match.Value;
            var label = ColorMarkup.Strip(EntityLabel.Chest(chest, Lang(player), 1, 1));
            if (!chest.Opened)
            {
                result.Add(player.Name, Loc.F(Lang(player), "error.chestClosed", label));
                result.Ok = false;
                return;
            }

            if (chest.IsEmpty)
            {
                result.Add(player.Name, Loc.F(Lang(player), "error.chestEmpty", label));
                result.Ok = false;
                return;
            }

            TakeLoot(result, player, itemPart, chest.Items.ToList(), chest.Gold, false, chest);
        }

        private void TakeLoot(CommandResult result, PlayerState player, string argument, List<Item> ground, int gold, bool roomWide, Chest? chest = null)
        {
            var wantAll = string.IsNullOrWhiteSpace(argument) ||
                          string.Equals(argument.Trim(), "all", StringComparison.OrdinalIgnoreCase);

            if (gold > 0 && (wantAll || string.Equals(argument.Trim(), "gold", StringComparison.OrdinalIgnoreCase)))
            {
                player.Character.Gold += gold;
                result.Add(player.Name, Loc.F(Lang(player), "ok.gold", gold));
                if (chest != null)
                {
                    chest.Gold = 0;
                }
                else
                {
                    TakeLootGold(player);
                }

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
                if (chest != null)
                {
                    chest.Items.Remove(item);
                }
                else
                {
                    RemoveLootItem(player, item);
                }

                EffectRuntime.RecomputeItem(item);
                player.Character.Inventory.Add(item);
                result.Add(player.Name, Loc.F(Lang(player), "ok.item", ColoredItemText(item, Lang(player), true)));
                return;
            }

            foreach (var item in ground.ToList())
            {
                if (chest != null)
                {
                    chest.Items.Remove(item);
                }
                else
                {
                    RemoveLootItem(player, item);
                }

                EffectRuntime.RecomputeItem(item);
                player.Character.Inventory.Add(item);
                result.Add(player.Name, Loc.F(Lang(player), "ok.item", ColoredItemText(item, Lang(player), true)));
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
            EffectRuntime.RecomputeItem(item);
            if (RefuseRequirements(result, player, item))
            {
                return;
            }

            if (item.Kind == ItemKind.Weapon)
            {
                if (!TryCombatCooldown(result, player, false))
                {
                    return;
                }

                player.Character.Weapon = item;
                SyncBattleGear(player);
                result.Add(player.Name, Loc.F(Lang(player), "ok.wield", ColoredItemText(item, Lang(player))));
            }
            else if (item.Kind == ItemKind.Armor)
            {
                if (!TryCombatCooldown(result, player, false))
                {
                    return;
                }

                player.Character.Armor = item;
                SyncBattleGear(player);
                result.Add(player.Name, Loc.F(Lang(player), "ok.wear", ColoredItemText(item, Lang(player))));
            }
            else
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.notEquip"));
                result.Ok = false;
            }
        }

        private void UseItem(CommandResult result, PlayerState player, string argument)
        {
            if (!string.IsNullOrWhiteSpace(argument))
            {
                var skill = EffectCatalog.Skills.Find(argument.Trim());
                if (skill != null && string.Equals(skill.Trigger, "onUse", StringComparison.OrdinalIgnoreCase) &&
                    EquippedSkills(player).Any(id => string.Equals(id, skill.Id, StringComparison.OrdinalIgnoreCase)))
                {
                    PulseSkills(result, player, "onUse");
                    return;
                }
            }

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

            result.Add(player.Name, Loc.F(Lang(player), "ok.potion", ColoredItemText(item, Lang(player)), before, player.Character.Hp));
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

            player.Character.Hp = player.Character.MaxHp + player.Character.GearHpBonus;
            player.Character.Mana = player.Character.MaxMana;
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
                var goods = GetShopOffers(player).Select(o => o.Item).ToList();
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
                var goods = GetShopOffers(player).Select(o => o.Item).ToList();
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
            var bought = TakeShopItem(player, itemId);
            player.Character.Inventory.Add(bought);
            result.Add(player.Name, Loc.F(Lang(player), "ok.bought", ColoredItemText(bought, Lang(player), true), player.Character.Gold));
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
                    potion.ZhName = template.Zh ?? "";
                    potion.ShortId = template.Id;
                    if (template.HealAmount > 0)
                    {
                        potion.HealAmount = template.HealAmount;
                    }
                }

                return potion;
            }

            var item = LootGenerator.FromTemplate(template, Math.Max(1, player.Character.DeepestDepth));
            item.Source = "shop";
            var entry = Content.Shop.FirstOrDefault(e => string.Equals(e.ItemId, itemId, StringComparison.OrdinalIgnoreCase));
            if (entry != null && !string.IsNullOrWhiteSpace(entry.QualityId))
            {
                item.QualityId = entry.QualityId;
            }

            EffectRuntime.FinishItem(_state.Rng, item);
            if (entry != null && !string.IsNullOrWhiteSpace(entry.QualityId))
            {
                item.QualityId = entry.QualityId;
                EffectRuntime.RecomputeItem(item);
            }

            return item;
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
            var view = new RoomView();
            if (player.BattleId != null && _state.Battles.ContainsKey(player.BattleId))
            {
                sb.AppendLine(BattleEngine.Render(_state.Battles[player.BattleId], lang));
                sb.Append(Loc.T(lang, "look.battleHint"));
                return sb.ToString();
            }

            Reveal(player);
            if (c.Area == AreaKind.Town)
            {
                GetTownTileTitleAndDescription(player, out var townTitle, out var townDescription);
                var townArgs = new object[] { townTitle, townDescription, ColorMarkup.Wrap("exit", FormatTownGridExits(player)) };
                var townHeader = ColorMarkup.Wrap("title", Loc.F(lang, "look.town", townArgs));
                sb.AppendLine(townHeader);
                if (TryRoomDescriptionRange(Loc.T(lang, "look.town"), townArgs, townHeader, out var descStart, out var descEnd))
                {
                    view.DescriptionStart = descStart;
                    view.DescriptionEnd = descEnd;
                }
                var townMonsters = TownMonsters(c.TownRoom);
                if (townMonsters.Count > 0)
                {
                    sb.AppendLine(Loc.F(lang, "look.monsters", EntityLabel.JoinCreatures(townMonsters, lang)));
                }

                if (GetTownRift(c.TownRoom) is SpatialRiftState townRift &&
                    townRift.ExpiresAtMs > _state.Clock.NowMs && townRift.Size > 0)
                {
                    sb.AppendLine(ColorMarkup.Wrap("map.rift", Loc.T(lang, "town.rift.here")));
                }

                var npcs = NpcsHere(player);
                if (npcs.Count > 0)
                {
                    AppendRoomNpcs(sb, view, npcs, lang, townDescription);
                }

                AppendTownChests(sb, player);
                var people = PeopleHere(player);
                if (people.Count > 0)
                {
                    sb.AppendLine(Loc.F(lang, "look.people", string.Join(", ", people.Select(EntityLabel.Player))));
                }

                AppendGround(sb, player);
                return RememberRoomView(player, view, sb.ToString().TrimEnd());
            }

            var tile = Map[c.X, c.Y];
            sb.AppendLine(ColorMarkup.Wrap("title", Loc.F(lang, "look.dungeon", c.X, c.Y, tile.Depth, Loc.DirectionName(lang, c.Facing))));
            var tileDescription = TileDescription(player, tile);
            view.DescriptionStart = ColorMarkup.Strip(sb.ToString()).Length;
            view.DescriptionEnd = view.DescriptionStart + ColorMarkup.Strip(tileDescription).Length;
            sb.AppendLine(tileDescription);
            var effLines = FormatTileEffectLines(tile, lang);
            if (!string.IsNullOrEmpty(effLines)) sb.Append(effLines);
            var exits = Map.Exits(c.X, c.Y).Select(d => Loc.DirectionName(lang, d));
            sb.AppendLine(Loc.F(lang, "look.exits", ColorMarkup.Wrap("exit", string.Join(", ", exits))));
            if (tile.HasMonsters)
            {
                sb.AppendLine(Loc.F(lang, "look.monsters", EntityLabel.JoinCreatures(tile.Monsters, lang)));
            }

            if (tile.Npcs.Count > 0)
            {
                AppendRoomNpcs(sb, view, tile.Npcs, lang, tileDescription);
            }

            AppendChests(sb, player);
            AppendCorpses(sb, player);
            AppendGround(sb, player);

            var here = PeopleHere(player);
            if (here.Count > 0)
            {
                sb.AppendLine(Loc.F(lang, "look.people", string.Join(", ", here.Select(EntityLabel.Player))));
            }

            sb.Append(Loc.F(lang, "look.party", PartyMembers(player).Count, CountOnTile(c.X, c.Y), DungeonMap.MaxOccupantsPerTile));
            return RememberRoomView(player, view, sb.ToString());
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

        private static string DescribeCreature(MonsterSpawn spawn, string lang)
        {
            var text = ColorMarkup.Strip(EntityLabel.Creature(spawn, lang, 1, 1)) + "  HP " + spawn.Hp + "/" + spawn.MaxHp;
            var extra = EffectText.DescribeCreature(spawn, lang, 0);
            return string.IsNullOrWhiteSpace(extra) ? text : text + "\n" + extra;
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
                    if (u.ConcealedNpc)
                    {
                        var fightingNpc = _state.LiveNpcs.FirstOrDefault(n => n.PlacementId == u.PlacementId);
                        if (fightingNpc != null) return DescribeLookCreature(player, fightingNpc);
                        return ColorMarkup.Strip(BattleEngine.Display(u, lang));
                    }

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
                    return DescribeLookCreature(player, monster.Value);
                }
            }

            if (player.Character.Area == AreaKind.Town)
            {
                var townMonster = TargetResolver.Resolve(TownMonsters(player.Character.TownRoom),
                    TargetResolver.MonsterIds, argument, lang);
                if (townMonster.Success && townMonster.Value != null)
                {
                    return DescribeLookCreature(player, townMonster.Value);
                }
            }

            var npcs = NpcsHere(player);
            var npc = TargetResolver.Resolve(npcs, TargetResolver.MonsterIds, argument, lang);
            if (npc.Success && npc.Value != null)
            {
                return DescribeLookCreature(player, npc.Value);
            }

            if (player.Character.Area == AreaKind.Dungeon || player.Character.Area == AreaKind.Town)
            {
                var chests = ChestsHere(player);
                var chest = TargetResolver.Resolve(chests, TargetResolver.ChestIds, argument, lang);
                if (chest.Success && chest.Value != null)
                {
                    return DescribeChest(player, chest.Value);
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
                var lootText = ColorMarkup.Strip(EntityLabel.Item(loot.Value, lang, 1, 1));
                var lootEffects = EffectText.DescribeEffects(loot.Value, lang, player.Character);
                return string.IsNullOrWhiteSpace(lootEffects) ? lootText : lootText + "\n" + lootEffects;
            }

            var inv = TargetResolver.Resolve(player.Character.Inventory, TargetResolver.ItemIds, argument, lang);
            if (inv.Success && inv.Value != null)
            {
                var text = ColorMarkup.Strip(EntityLabel.Item(inv.Value, lang, 1, 1));
                var effects = EffectText.DescribeEffects(inv.Value, lang, player.Character);
                return string.IsNullOrWhiteSpace(effects) ? text : text + "\n" + effects;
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
            var variantKey = tile.Kind == TileKind.Start ? "start"
                : tile.Kind == TileKind.Exit ? "exit"
                : tile.Kind == TileKind.Chest ? "chest"
                : (tile.Depth <= 1 ? "floor1" : tile.Depth == 2 ? "floor2" : "floor3");
            if (Content.World != null && Content.World.DungeonTileDescriptions != null &&
                Content.World.DungeonTileDescriptions.TryGetValue(variantKey, out var variants) &&
                variants != null && variants.Count > 0)
            {
                var hash = unchecked((tile.X * 73856093) ^ (tile.Y * 19349663) ^ (tile.Depth * 83492791));
                var idx = (int)((uint)hash % (uint)variants.Count);
                var picked = variants[idx];
                var vText = Loc.IsChinese(lang) ? picked.Zh : picked.En;
                if (!string.IsNullOrWhiteSpace(vText))
                {
                    if (tile.HasMonsters) vText += Loc.T(lang, "tile.monsters");
                    return vText;
                }
            }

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
                return string.Equals(a.Character.TownMapId ?? MapIds.Town, b.Character.TownMapId ?? MapIds.Town, StringComparison.OrdinalIgnoreCase) &&
                       a.Character.X == b.Character.X && a.Character.Y == b.Character.Y;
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
            var radius = player.Character.Area == AreaKind.Town
                ? (TownGrid.FindInteriorByMapId(mapId) != null ? Math.Max(width, height) : 3)
                : 2;
            for (var y = cy - radius; y <= cy + radius; y++)
            {
                for (var x = cx - radius; x <= cx + radius; x++)
                {
                    if (x >= 0 && y >= 0 && x < width && y < height &&
                        (radius >= Math.Max(width, height) || Directions.Manhattan(cx, cy, x, y) <= radius))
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
                case TownRoom.Hall: return Loc.T(Lang(player), "town.hall");
                case TownRoom.Tower: return Loc.T(Lang(player), "town.tower");
                case TownRoom.Alley: return Loc.T(Lang(player), "town.alley");
                case TownRoom.Temple: return Loc.T(Lang(player), "town.temple");
                case TownRoom.Lodge: return Loc.T(Lang(player), "town.lodge");
                case TownRoom.Stage: return Loc.T(Lang(player), "town.stage");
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
                case TownRoom.Hall: return Loc.T(Lang(player), "town.hall.desc");
                case TownRoom.Tower: return Loc.T(Lang(player), "town.tower.desc");
                case TownRoom.Alley: return Loc.T(Lang(player), "town.alley.desc");
                case TownRoom.Temple: return Loc.T(Lang(player), "town.temple.desc");
                case TownRoom.Lodge: return Loc.T(Lang(player), "town.lodge.desc");
                case TownRoom.Stage: return Loc.T(Lang(player), "town.stage.desc");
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
                case TownRoom.Hall: return Loc.T(Lang(player), "town.hall.exits");
                case TownRoom.Tower: return Loc.T(Lang(player), "town.tower.exits");
                case TownRoom.Alley: return Loc.T(Lang(player), "town.alley.exits");
                case TownRoom.Temple: return Loc.T(Lang(player), "town.temple.exits");
                case TownRoom.Lodge: return Loc.T(Lang(player), "town.lodge.exits");
                case TownRoom.Stage: return Loc.T(Lang(player), "town.stage.exits");
                default: return Loc.T(Lang(player), "town.square.exits");
            }
        }
    }
}
