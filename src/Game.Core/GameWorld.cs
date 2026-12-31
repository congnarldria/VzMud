using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Core
{
    /// <summary>
    /// Server-authoritative world. Movement, parties, combat, and loot are validated here.
    /// Client-supplied numbers are never trusted.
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
        private readonly Dictionary<TownRoom, List<Item>> _townGround = new Dictionary<TownRoom, List<Item>>();
        private readonly Dictionary<TownRoom, int> _townGold = new Dictionary<TownRoom, int>();
        private readonly LocalAutoDecisionProvider _localAuto = new LocalAutoDecisionProvider();
        private readonly IGameClock _clock;

        public GameWorld(int seed = 20261231, IGameClock? clock = null, int combatIntervalMs = DefaultCombatIntervalMs, bool aggro = false)
        {
            _rng = new Random(seed);
            _clock = clock ?? new SystemGameClock();
            CombatIntervalMs = combatIntervalMs < 200 ? 200 : combatIntervalMs;
            AggroEnabled = aggro;
            Map = DungeonMap.CreateDefault();
            foreach (TownRoom room in Enum.GetValues(typeof(TownRoom)))
            {
                _townGround[room] = new List<Item>();
                _townGold[room] = 0;
            }
        }

        public DungeonMap Map { get; }

        public int CombatIntervalMs { get; }

        /// <summary>Global aggression switch. Default off: monsters wait until a player uses kill or hit.</summary>
        public bool AggroEnabled { get; }

        public IGameClock Clock
        {
            get { return _clock; }
        }

        /// <summary>Optional AI_BYOK provider. Without it, advisor mode falls back to LocalAuto.</summary>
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
                    result.Add(character.Name, Loc.T(character.Lang, "login.alreadyOnline"));
                    return result;
                }

                ClampCharacter(character);
                var state = existing ?? new PlayerState();
                state.Character = character;
                state.Online = true;
                state.BattleId = null;
                state.PartyId = null;
                state.PendingInvitePartyId = null;
                state.FollowTarget = null;
                state.Explored = new HashSet<string>(character.ExploredKeys ?? new List<string>());
                _players[character.Name] = state;

                result.Add(character.Name, Loc.F(Lang(state), "login.welcome", character.Name));
                AppendLook(result, state);
                result.Add(character.Name, Loc.F(Lang(state), "login.enterWorld", character.Name), MessageScope.OthersOnTile);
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
                    RemoveFromParty(result, player, true);
                }

                player.Online = false;
                player.FollowTarget = null;
                PersistExplored(player);
                result.Add(player.Name, Loc.F(Lang(player), "login.leaveWorld", player.Name), MessageScope.OthersOnTile);
                result.Disconnect = true;
                return result;
            }
        }

        public CommandResult ExecuteText(string name, string line)
        {
            lock (_sync)
            {
                var result = new CommandResult();
                var player = Find(name);
                if (player == null || !player.Online)
                {
                    result.Ok = false;
                    result.Add(name, Loc.T("en", "login.notInWorld"));
                    return result;
                }

                var expanded = ExpandAlias(player, line ?? "");
                RememberHistory(player, line ?? "");
                SyncBattleHp(player);
                Dispatch(result, player, CommandParser.Parse(expanded));
                return result;
            }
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
                    result.Add(name, Loc.T("en", "login.notInWorld"));
                    return result;
                }

                if (command == null)
                {
                    command = ActionCommand.Of(ActionType.Look);
                }

                SyncBattleHp(player);
                Dispatch(result, player, command);
                return result;
            }
        }

        /// <summary>Advance every LocalAuto / AI_BYOK player one step. The server calls this on a timer.</summary>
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
                        TickAutoCombat(result, player);
                        continue;
                    }

                    if (!CanLeadExploration(player))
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
                        result.Add(player.Name, Loc.T(Lang(player), "ok.aiOffline"));
                    }

                    if (player.Character.Mode == ControlMode.AiByok && provider != _localAuto)
                    {
                        var fallback = provider as FallbackDecisionProvider;
                        if (fallback != null && fallback.LastFallbackReason != null)
                        {
                            result.Add(player.Name, Loc.T(Lang(player), "ok.aiOffline"));
                        }
                    }

                    result.Add(player.Name, Loc.F(Lang(player), "ok.auto", string.IsNullOrEmpty(cmd.Raw) ? cmd.Type.ToString() : cmd.Raw));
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
                    var label = Loc.DirectionName("en", d);
                    if (!player.Explored.Contains(DungeonMap.Key(nx, ny)))
                    {
                        ctx.VisibleExits.Insert(0, label);
                    }
                    else
                    {
                        ctx.VisibleExits.Add(label);
                    }
                }
            }

            if (player.BattleId != null && _battles.ContainsKey(player.BattleId))
            {
                ctx.Battle = _battles[player.BattleId];
            }

            return ctx;
        }

        private void TickAutoCombat(CommandResult result, PlayerState player)
        {
            SyncBattleHp(player);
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
            }

            if (cmd.Type == ActionType.UseItem)
            {
                result.Add(player.Name, Loc.F(Lang(player), "ok.auto", string.IsNullOrEmpty(cmd.Raw) ? "use potion" : cmd.Raw));
                Dispatch(result, player, cmd);
                return;
            }

            if (cmd.Type == ActionType.Attack && player.BattleId != null && _battles.ContainsKey(player.BattleId))
            {
                var battle = _battles[player.BattleId];
                var unit = battle.FindUnit(player.Name);
                if (unit == null || !unit.Alive)
                {
                    return;
                }

                string error;
                var target = BattleEngine.FindTarget(battle, unit, cmd.Argument, null, null, Lang(player), out error);
                if (target != null && !string.Equals(unit.TargetId, target.Id, StringComparison.OrdinalIgnoreCase))
                {
                    unit.TargetId = target.Id;
                    result.Add(player.Name, Loc.F(Lang(player), "ok.auto", "kill " + BattleEngine.Display(target, Lang(player))));
                }
            }
        }

        private void Dispatch(CommandResult result, PlayerState player, ActionCommand command)
        {
            if (player.BattleId != null && IsCombatBlocked(command))
            {
                if (command.Type == ActionType.Quit)
                {
                    result.Add(player.Name, Loc.T(Lang(player), "ok.battleQuit"));
                    result.Disconnect = true;
                    return;
                }

                result.Add(player.Name, Loc.T(Lang(player), "error.battleMoveHint"));
                result.Ok = false;
                return;
            }

            switch (command.Type)
            {
                case ActionType.Look:
                    HandleLook(result, player, command.Argument);
                    break;
                case ActionType.Help:
                    result.Add(player.Name, TextRenderer.Help(Lang(player), command.Argument));
                    break;
                case ActionType.Status:
                case ActionType.Score:
                    result.Add(player.Name, TextRenderer.Status(player.Character, player.Character.Mode, Lang(player)));
                    break;
                case ActionType.Hp:
                    result.Add(player.Name, Loc.F(Lang(player), "ok.hp", player.Character.Hp, player.Character.MaxHp));
                    break;
                case ActionType.Inventory:
                    result.Add(player.Name, TextRenderer.Inventory(player.Character, Lang(player)));
                    break;
                case ActionType.Who:
                    result.Add(player.Name, Loc.F(Lang(player), "ok.who", string.Join(", ", OnlineNamesUnlocked())));
                    break;
                case ActionType.Map:
                    HandleMap(result, player);
                    break;
                case ActionType.Say:
                    HandleSay(result, player, command.Argument);
                    break;
                case ActionType.Quit:
                    result.Add(player.Name, Loc.T(Lang(player), "login.bye"));
                    result.Disconnect = true;
                    break;
                case ActionType.MoveCompass:
                    HandleMove(result, player, command.Compass ?? Direction.North, true);
                    break;
                case ActionType.Go:
                    HandleGo(result, player, command);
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
                case ActionType.Drop:
                    DropItem(result, player, command.Argument);
                    break;
                case ActionType.Give:
                    GiveItem(result, player, command.Argument);
                    break;
                case ActionType.Equip:
                    Equip(result, player, command.Argument);
                    break;
                case ActionType.Wield:
                    Wield(result, player, command.Argument);
                    break;
                case ActionType.Unwield:
                    Unwield(result, player);
                    break;
                case ActionType.Wear:
                    Wear(result, player, command.Argument);
                    break;
                case ActionType.Remove:
                    RemoveGear(result, player, command.Argument);
                    break;
                case ActionType.UseItem:
                    UseItem(result, player, command.Argument);
                    break;
                case ActionType.Rest:
                    Rest(result, player);
                    break;
                case ActionType.BuyPotion:
                    Buy(result, player, command.Argument);
                    break;
                case ActionType.ShopList:
                    ShopList(result, player);
                    break;
                case ActionType.PartyInvite:
                    Invite(result, player, command.Argument);
                    break;
                case ActionType.PartyAccept:
                case ActionType.PartyJoin:
                    AcceptInvite(result, player);
                    break;
                case ActionType.PartyDecline:
                    DeclineInvite(result, player);
                    break;
                case ActionType.PartyLeave:
                    LeaveParty(result, player);
                    break;
                case ActionType.PartyDisband:
                    DisbandParty(result, player);
                    break;
                case ActionType.PartyStatus:
                    ShowParty(result, player);
                    break;
                case ActionType.Follow:
                    Follow(result, player, command.Argument);
                    break;
                case ActionType.Tell:
                    Tell(result, player, command.Argument);
                    break;
                case ActionType.Reply:
                    Reply(result, player, command.Argument);
                    break;
                case ActionType.Chat:
                    Chat(result, player, command.Argument);
                    break;
                case ActionType.Emote:
                    Emote(result, player, command.Argument);
                    break;
                case ActionType.Alias:
                    HandleAlias(result, player, command.Argument);
                    break;
                case ActionType.History:
                    ShowHistory(result, player);
                    break;
                case ActionType.SetLang:
                    SetLang(result, player, command.Argument);
                    break;
                case ActionType.Attack:
                    EngageOrSwitch(result, player, command.Argument);
                    break;
                case ActionType.Flee:
                    TryFlee(result, player);
                    break;
                case ActionType.BattleMove:
                case ActionType.BattleWait:
                    result.Add(player.Name, Loc.T(Lang(player), player.BattleId != null ? "ok.realtime" : "error.notInBattleShort"));
                    result.Ok = player.BattleId != null;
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
                    result.Add(player.Name, Loc.T(Lang(player), "ok.keyHint"));
                    break;
                default:
                    result.Ok = false;
                    result.Add(player.Name, Loc.F(Lang(player), "error.unknown", command.Raw));
                    break;
            }
        }

        private static bool IsCombatBlocked(ActionCommand command)
        {
            switch (command.Type)
            {
                case ActionType.MoveCompass:
                case ActionType.Go:
                case ActionType.Forward:
                case ActionType.Back:
                case ActionType.EnterDungeon:
                case ActionType.LeaveDungeon:
                case ActionType.Rest:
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

        private List<PlayerState> OnlinePlayers()
        {
            return _players.Values.Where(p => p.Online).ToList();
        }

        private static string Lang(PlayerState player)
        {
            return Loc.Normalize(player.Character.Lang);
        }

        private static void ClampCharacter(Character c)
        {
            if (c.MaxHp < 1) c.MaxHp = 36;
            if (c.Hp < 1) c.Hp = 1;
            if (c.Hp > c.MaxHp) c.Hp = c.MaxHp;
            if (c.Level < 1) c.Level = 1;
            if (c.Inventory == null) c.Inventory = new List<Item>();
            c.Aliases = CopyAliases(c.Aliases);
            c.Lang = Loc.Normalize(c.Lang);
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

        private BattleSnapshot ToBattleSnapshot(BattleState battle)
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
                    Acted = _clock.NowMs < u.NextAttackMs,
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

        private static string ExpandAlias(PlayerState player, string line)
        {
            var text = CommandParser.Normalize(line);
            player.Character.Aliases = CopyAliases(player.Character.Aliases);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (var depth = 0; depth < 8; depth++)
            {
                if (string.IsNullOrWhiteSpace(text))
                {
                    return text;
                }

                var space = text.IndexOf(' ');
                var verb = space < 0 ? text : text.Substring(0, space);
                var rest = space < 0 ? "" : text.Substring(space + 1).Trim();
                if (string.Equals(verb, "alias", StringComparison.OrdinalIgnoreCase))
                {
                    return text;
                }

                string replacement;
                if (!player.Character.Aliases.TryGetValue(verb, out replacement) || string.IsNullOrWhiteSpace(replacement))
                {
                    return text;
                }

                var expanded = replacement.Replace("$*", rest).Trim();
                var expandedVerb = FirstWord(expanded);
                // A self-alias such as "map" -> "map" must stop and run the built-in command.
                if (string.Equals(expandedVerb, verb, StringComparison.OrdinalIgnoreCase))
                {
                    return text;
                }

                // A saved cycle such as m -> map -> m stops on the current command.
                // If that command is a built-in like map, the built-in still runs.
                if (seen.Contains(verb) || seen.Contains(expandedVerb))
                {
                    return text;
                }

                seen.Add(verb);
                text = expanded;
            }

            return text;
        }

        internal static Dictionary<string, string> CopyAliases(Dictionary<string, string>? source)
        {
            var copy = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (source == null)
            {
                return copy;
            }

            foreach (var pair in source)
            {
                if (string.IsNullOrWhiteSpace(pair.Key))
                {
                    continue;
                }

                copy[pair.Key.Trim()] = pair.Value ?? "";
            }

            return copy;
        }

        internal static string FirstWord(string text)
        {
            var normalized = CommandParser.Normalize(text ?? "");
            if (normalized.Length == 0)
            {
                return "";
            }

            var space = normalized.IndexOf(' ');
            return space < 0 ? normalized : normalized.Substring(0, space);
        }

        /// <summary>
        /// Returns true when setting name to command would create a self-alias or a cycle.
        /// reason is "self" or the alias chain that loops.
        /// </summary>
        internal static bool AliasWouldLoop(Dictionary<string, string> aliases, string name, string command, out string reason)
        {
            reason = "";
            var first = FirstWord(command);
            if (string.Equals(first, name, StringComparison.OrdinalIgnoreCase))
            {
                reason = "self";
                return true;
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            seen.Add(name);
            var chain = name;
            var current = first;
            for (var step = 0; step < 16; step++)
            {
                if (string.IsNullOrWhiteSpace(current))
                {
                    return false;
                }

                chain = chain + " -> " + current;
                if (!seen.Add(current))
                {
                    reason = chain;
                    return true;
                }

                string next;
                if (string.Equals(current, name, StringComparison.OrdinalIgnoreCase))
                {
                    next = command;
                }
                else if (!aliases.TryGetValue(current, out next) || string.IsNullOrWhiteSpace(next))
                {
                    return false;
                }

                current = FirstWord(next);
            }

            reason = chain;
            return true;
        }

        private static void RememberHistory(PlayerState player, string line)
        {
            var text = (line ?? "").Trim();
            if (text.Length == 0)
            {
                return;
            }

            player.History.Add(text);
            while (player.History.Count > 30)
            {
                player.History.RemoveAt(0);
            }
        }
    }
}
