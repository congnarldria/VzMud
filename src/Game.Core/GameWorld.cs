using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Core
{
    /// <summary>
    /// 伺服器權威世界。所有移動、組隊、戰鬥、掉落都在此驗證，絕不信任客戶端數值。
    /// </summary>
    public sealed partial class GameWorld
    {
        public const int PotionPrice = 10;

        private readonly object _sync = new object();
        private readonly Random _rng;
        private readonly Dictionary<string, PlayerState> _players =
            new Dictionary<string, PlayerState>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Party> _parties = new Dictionary<string, Party>();
        private readonly Dictionary<string, BattleState> _battles = new Dictionary<string, BattleState>();
        private readonly LocalAutoDecisionProvider _localAuto = new LocalAutoDecisionProvider();

        public GameWorld(int seed = 20261231)
        {
            _rng = new Random(seed);
            Map = DungeonMap.CreateDefault();
        }

        public DungeonMap Map { get; }

        /// <summary>可選的 AI_BYOK 決策器；未設定時軍師模式會降級為 LocalAuto。</summary>
        public IDecisionProvider? AiProvider { get; set; }

        public CommandResult Join(Character character)
        {
            if (character == null)
            {
                throw new ArgumentNullException(nameof(character));
            }

            lock (_sync)
            {
                var result = new CommandResult();
                PlayerState existing;
                if (_players.TryGetValue(character.Name, out existing) && existing.Online)
                {
                    result.Ok = false;
                    result.Add(character.Name, "此角色已在線上。");
                    return result;
                }

                ClampCharacter(character);
                var state = existing ?? new PlayerState();
                state.Character = character;
                state.Online = true;
                state.BattleId = null;
                state.PartyId = null;
                state.PendingInvitePartyId = null;
                state.Explored = new HashSet<string>(character.ExploredKeys ?? new List<string>());
                _players[character.Name] = state;

                result.Add(character.Name, "歡迎回來，" + character.Name + "。輸入「說明」查看指令。");
                AppendLook(result, state);
                result.Add(character.Name, character.Name + " 進入了世界。", MessageScope.OthersOnTile);
                return result;
            }
        }

        public CommandResult Leave(string name)
        {
            lock (_sync)
            {
                var result = new CommandResult();
                var player = Find(name);
                if (player == null)
                {
                    return result;
                }

                if (player.BattleId != null)
                {
                    ForfeitBattle(result, player);
                }

                if (player.PartyId != null)
                {
                    RemoveFromParty(result, player, "離線離開隊伍。");
                }

                player.Online = false;
                PersistExplored(player);
                result.Add(player.Name, player.Name + " 離開了世界。", MessageScope.OthersOnTile);
                result.Disconnect = true;
                return result;
            }
        }

        public CommandResult ExecuteText(string name, string line)
        {
            return Execute(name, CommandParser.Parse(line));
        }

        public CommandResult Execute(string name, ActionCommand command)
        {
            lock (_sync)
            {
                var result = new CommandResult();
                var player = Find(name);
                if (player == null || !player.Online)
                {
                    result.Ok = false;
                    result.Add(name, "尚未進入世界。");
                    return result;
                }

                if (command == null)
                {
                    command = ActionCommand.Of(ActionType.Look);
                }

                Dispatch(result, player, command);
                return result;
            }
        }

        /// <summary>讓所有 LocalAuto / AI_BYOK 玩家各走一步。由伺服器定時呼叫。</summary>
        public CommandResult TickAuto()
        {
            lock (_sync)
            {
                var result = new CommandResult();
                var snapshot = _players.Values.Where(p => p.Online).Select(p => p.Name).ToList();
                foreach (var name in snapshot)
                {
                    var player = Find(name);
                    if (player == null || !player.Online)
                    {
                        continue;
                    }

                    if (player.Character.Mode == ControlMode.Manual)
                    {
                        continue;
                    }

                    if (player.BattleId != null)
                    {
                        var battle = _battles[player.BattleId];
                        if (!IsActorsPhase(battle, player))
                        {
                            continue;
                        }

                        var unit = battle.FindUnit(player.Name);
                        if (unit == null || !unit.Alive || unit.HasActed)
                        {
                            continue;
                        }
                    }
                    else if (!CanLeadExploration(player))
                    {
                        continue;
                    }

                    var ctx = BuildContext(player);
                    var provider = ResolveProvider(player);
                    ActionCommand cmd;
                    try
                    {
                        cmd = provider.Decide(ctx);
                    }
                    catch (Exception)
                    {
                        cmd = _localAuto.Decide(ctx);
                        result.Add(player.Name, "AI 暫時離線，已自動切換為本地掛機模式。");
                    }

                    if (player.Character.Mode == ControlMode.AiByok && provider != _localAuto)
                    {
                        var fallback = provider as FallbackDecisionProvider;
                        if (fallback != null && fallback.LastFallbackReason != null)
                        {
                            result.Add(player.Name, "AI 暫時離線，已自動切換為本地掛機模式。");
                        }
                    }

                    result.Add(player.Name, "〔掛機〕" + (string.IsNullOrEmpty(cmd.Raw) ? cmd.Type.ToString() : cmd.Raw));
                    Dispatch(result, player, cmd);
                }

                return result;
            }
        }

        public PlayerState? GetPlayer(string name)
        {
            lock (_sync)
            {
                return Find(name);
            }
        }

        public Character? ExportCharacter(string name)
        {
            lock (_sync)
            {
                var p = Find(name);
                if (p == null)
                {
                    return null;
                }

                PersistExplored(p);
                SyncBattleHp(p);
                return p.Character;
            }
        }

        public List<string> OnlineNames()
        {
            lock (_sync)
            {
                return _players.Values.Where(p => p.Online).Select(p => p.Name).ToList();
            }
        }

        public MinimapSnapshot BuildSnapshot(string name)
        {
            lock (_sync)
            {
                var player = Find(name);
                var snap = new MinimapSnapshot { PlayerName = name };
                if (player == null)
                {
                    return snap;
                }

                var c = player.Character;
                snap.Area = c.Area == AreaKind.Dungeon ? "dungeon" : "town";
                snap.TownRoom = c.TownRoom.ToString();
                snap.X = c.X;
                snap.Y = c.Y;
                snap.Facing = Directions.ToGlyph(c.Facing);
                snap.Hp = c.Hp;
                snap.MaxHp = c.MaxHp;
                snap.Gold = c.Gold;
                snap.Mode = c.Mode.ToString();
                snap.Width = Map.Width;
                snap.Height = Map.Height;

                if (c.Area == AreaKind.Dungeon)
                {
                    Reveal(player);
                    for (var y = 0; y < Map.Height; y++)
                    {
                        for (var x = 0; x < Map.Width; x++)
                        {
                            var key = DungeonMap.Key(x, y);
                            var explored = player.Explored.Contains(key);
                            var visible = explored && Directions.Manhattan(c.X, c.Y, x, y) <= 3;
                            var tile = Map[x, y];
                            snap.Tiles.Add(new MinimapTile
                            {
                                X = x,
                                Y = y,
                                Explored = explored,
                                Visible = visible,
                                Kind = !explored ? "unknown" : KindName(tile),
                                HasMonster = visible && tile.HasMonsters,
                                HasChest = visible && tile.Kind == TileKind.Chest && !tile.ChestOpened,
                                HasLoot = visible && (tile.GroundItems.Count > 0 || tile.GroundGold > 0),
                                OccupantCount = visible ? CountOnTile(x, y) : 0,
                                Depth = tile.Depth
                            });
                        }
                    }

                    foreach (var other in _players.Values)
                    {
                        if (other.Online && other.Character.Area == AreaKind.Dungeon &&
                            player.Explored.Contains(DungeonMap.Key(other.Character.X, other.Character.Y)))
                        {
                            snap.Occupants.Add(new OccupantSnapshot
                            {
                                Name = other.Name,
                                X = other.Character.X,
                                Y = other.Character.Y,
                                Facing = Directions.ToGlyph(other.Character.Facing)
                            });
                        }
                    }
                }

                foreach (var member in PartyMembers(player))
                {
                    snap.Party.Add(new PartyMemberSnapshot
                    {
                        Name = member.Name,
                        Hp = member.Character.Hp,
                        MaxHp = member.Character.MaxHp,
                        Leader = IsLeader(member),
                        Online = member.Online
                    });
                }

                if (player.BattleId != null && _battles.ContainsKey(player.BattleId))
                {
                    snap.Battle = ToBattleSnapshot(_battles[player.BattleId]);
                }

                return snap;
            }
        }

        public DecisionContext BuildContext(PlayerState player)
        {
            var c = player.Character;
            var ctx = new DecisionContext
            {
                PlayerName = player.Name,
                Mode = c.Mode,
                Area = c.Area,
                TownRoom = c.TownRoom,
                X = c.X,
                Y = c.Y,
                Facing = c.Facing,
                Hp = c.Hp,
                MaxHp = c.MaxHp,
                HasPotion = c.Inventory.Any(i => i.Kind == ItemKind.Potion),
                IsPartyLeader = CanLeadExploration(player),
                InBattle = player.BattleId != null,
                BattleUnitId = player.Name
            };

            if (c.Area == AreaKind.Dungeon)
            {
                var tile = Map[c.X, c.Y];
                ctx.TileHasChest = tile.Kind == TileKind.Chest && !tile.ChestOpened;
                ctx.TileHasLoot = tile.GroundItems.Count > 0 || tile.GroundGold > 0;
                ctx.TileHasMonsters = tile.HasMonsters;
                foreach (var d in Map.Exits(c.X, c.Y))
                {
                    int dx, dy;
                    Directions.Offset(d, out dx, out dy);
                    var nx = c.X + dx;
                    var ny = c.Y + dy;
                    if (!player.Explored.Contains(DungeonMap.Key(nx, ny)))
                    {
                        ctx.VisibleExits.Insert(0, Directions.ToChinese(d));
                    }
                    else
                    {
                        ctx.VisibleExits.Add(Directions.ToChinese(d));
                    }
                }
            }

            if (player.BattleId != null && _battles.ContainsKey(player.BattleId))
            {
                ctx.Battle = _battles[player.BattleId];
            }

            return ctx;
        }

        private void Dispatch(CommandResult result, PlayerState player, ActionCommand command)
        {
            if (player.BattleId != null && IsBattleCommand(command))
            {
                HandleBattleCommand(result, player, command);
                return;
            }

            switch (command.Type)
            {
                case ActionType.Look:
                    AppendLook(result, player);
                    break;
                case ActionType.Help:
                    result.Add(player.Name, TextRenderer.Help());
                    break;
                case ActionType.Status:
                    result.Add(player.Name, TextRenderer.Status(player.Character, player.Character.Mode));
                    break;
                case ActionType.Inventory:
                    result.Add(player.Name, TextRenderer.Inventory(player.Character));
                    break;
                case ActionType.Who:
                    result.Add(player.Name, "在線：" + string.Join("、", OnlineNamesUnlocked()));
                    break;
                case ActionType.Map:
                    HandleMap(result, player);
                    break;
                case ActionType.Say:
                    HandleSay(result, player, command.Argument);
                    break;
                case ActionType.Quit:
                    result.Add(player.Name, "再見。進度已交由伺服器保存。");
                    result.Disconnect = true;
                    break;
                case ActionType.MoveCompass:
                    HandleMove(result, player, command.Compass ?? Direction.North, true);
                    break;
                case ActionType.Forward:
                    HandleMove(result, player, player.Character.Facing, false);
                    break;
                case ActionType.Back:
                    HandleMove(result, player, Directions.Opposite(player.Character.Facing), false);
                    break;
                case ActionType.TurnLeft:
                    TurnParty(result, player, Directions.TurnLeft(player.Character.Facing));
                    break;
                case ActionType.TurnRight:
                    TurnParty(result, player, Directions.TurnRight(player.Character.Facing));
                    break;
                case ActionType.EnterDungeon:
                    EnterDungeon(result, player);
                    break;
                case ActionType.LeaveDungeon:
                    LeaveDungeon(result, player);
                    break;
                case ActionType.OpenChest:
                    OpenChest(result, player);
                    break;
                case ActionType.Pickup:
                    Pickup(result, player, command.Argument);
                    break;
                case ActionType.Equip:
                    Equip(result, player, command.Argument);
                    break;
                case ActionType.UseItem:
                    UseItem(result, player, command.Argument);
                    break;
                case ActionType.Rest:
                    Rest(result, player);
                    break;
                case ActionType.BuyPotion:
                    BuyPotion(result, player);
                    break;
                case ActionType.PartyInvite:
                    Invite(result, player, command.Argument);
                    break;
                case ActionType.PartyAccept:
                    AcceptInvite(result, player);
                    break;
                case ActionType.PartyDecline:
                    DeclineInvite(result, player);
                    break;
                case ActionType.PartyLeave:
                    LeaveParty(result, player);
                    break;
                case ActionType.PartyStatus:
                    ShowParty(result, player);
                    break;
                case ActionType.Attack:
                    result.Add(player.Name, "現在不在戰鬥中。靠近怪物或進入競技場後再攻擊。");
                    result.Ok = false;
                    break;
                case ActionType.BattleMove:
                case ActionType.BattleWait:
                    result.Add(player.Name, "現在不在戰鬥中。");
                    result.Ok = false;
                    break;
                case ActionType.ArenaChallenge:
                    Challenge(result, player, command.Argument);
                    break;
                case ActionType.SetAuto:
                    SetMode(result, player, string.Equals(command.Argument, "ai", StringComparison.OrdinalIgnoreCase) ||
                                           command.Argument.Contains("軍師")
                        ? ControlMode.AiByok
                        : ControlMode.LocalAuto);
                    break;
                case ActionType.SetManual:
                    SetMode(result, player, ControlMode.Manual);
                    break;
                case ActionType.SetAi:
                    SetMode(result, player, ControlMode.AiByok);
                    break;
                case ActionType.SetAiConfig:
                    result.Add(player.Name, "請在伺服器端以環境變數或之後的客戶端設定 BYOK，不要把金鑰打在公開頻道。核心不會保存明文金鑰。");
                    break;
                default:
                    result.Ok = false;
                    result.Add(player.Name, "聽不懂「" + command.Raw + "」。輸入「說明」查看指令。");
                    break;
            }
        }

        private static bool IsBattleCommand(ActionCommand command)
        {
            switch (command.Type)
            {
                case ActionType.Attack:
                case ActionType.BattleMove:
                case ActionType.BattleWait:
                case ActionType.MoveCompass:
                case ActionType.Forward:
                case ActionType.Back:
                case ActionType.Look:
                case ActionType.Map:
                case ActionType.UseItem:
                case ActionType.Status:
                case ActionType.Inventory:
                case ActionType.Say:
                case ActionType.Help:
                case ActionType.SetAuto:
                case ActionType.SetManual:
                case ActionType.SetAi:
                case ActionType.Quit:
                    return true;
                default:
                    return false;
            }
        }

        private IDecisionProvider ResolveProvider(PlayerState player)
        {
            if (player.Character.Mode == ControlMode.AiByok)
            {
                if (AiProvider != null)
                {
                    return AiProvider;
                }

                return _localAuto;
            }

            return _localAuto;
        }

        private PlayerState? Find(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return null;
            }

            PlayerState state;
            return _players.TryGetValue(name, out state) ? state : null;
        }

        private List<string> OnlineNamesUnlocked()
        {
            return _players.Values.Where(p => p.Online).Select(p => p.Name).ToList();
        }

        private static void ClampCharacter(Character c)
        {
            if (c.MaxHp < 1) c.MaxHp = 36;
            if (c.Hp < 1) c.Hp = 1;
            if (c.Hp > c.MaxHp) c.Hp = c.MaxHp;
            if (c.Level < 1) c.Level = 1;
            if (c.Inventory == null) c.Inventory = new List<Item>();
            foreach (var item in c.Inventory)
            {
                LootGenerator.ClampToDepth(item);
            }

            if (c.Weapon != null) LootGenerator.ClampToDepth(c.Weapon);
            if (c.Armor != null) LootGenerator.ClampToDepth(c.Armor);
        }

        private static void PersistExplored(PlayerState player)
        {
            player.Character.ExploredKeys = player.Explored.ToList();
        }

        private static string KindName(DungeonTile tile)
        {
            switch (tile.Kind)
            {
                case TileKind.Wall: return "wall";
                case TileKind.Start: return "start";
                case TileKind.Exit: return "exit";
                case TileKind.Chest: return tile.ChestOpened ? "floor" : "chest";
                default: return "floor";
            }
        }

        private static BattleSnapshot ToBattleSnapshot(BattleState battle)
        {
            var snap = new BattleSnapshot
            {
                Width = battle.Width,
                Height = battle.Height,
                Phase = battle.Phase.ToString(),
                Turn = battle.TurnNumber,
                IsArena = battle.IsArena
            };
            foreach (var u in battle.Units)
            {
                snap.Units.Add(new BattleUnitSnapshot
                {
                    Id = u.Id,
                    Name = u.DisplayName,
                    Glyph = u.Glyph,
                    Side = u.Side.ToString(),
                    X = u.X,
                    Y = u.Y,
                    Hp = u.Hp,
                    MaxHp = u.MaxHp,
                    Acted = u.HasActed,
                    Owner = u.OwnerPlayerName
                });
            }

            for (var x = 0; x < battle.Width; x++)
            {
                for (var y = 0; y < battle.Height; y++)
                {
                    if (battle.Blocked[x, y])
                    {
                        snap.Blocked.Add(new BattleCellSnapshot { X = x, Y = y });
                    }
                }
            }

            return snap;
        }
    }
}
