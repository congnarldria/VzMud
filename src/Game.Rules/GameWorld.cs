using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Core
{
    /// <summary>
    /// Server-authoritative world. Movement, parties, combat, and loot are validated here.
    /// Client-supplied numbers are never trusted.
    /// </summary>
    public sealed partial class GameWorld : IGameWorld, IWebTownMap
    {
        public const int PotionPrice = 10;

        private readonly WorldState _state;
        private readonly LocalAutoDecisionProvider _localAuto = new LocalAutoDecisionProvider();

        public GameWorld(int seed = 20261231, IGameClock? clock = null, int combatIntervalMs = DefaultCombatIntervalMs, bool aggro = false)
            : this(new WorldState(seed, clock, combatIntervalMs, aggro))
        {
        }

        public GameWorld(WorldState state)
        {
            _state = state ?? throw new ArgumentNullException(nameof(state));
            if (!_state.ContentApplied)
            {
                ApplyContentUnlocked(_state.Content ?? ContentPack.CreateBuiltIn());
                _state.ContentApplied = true;
            }
            else
            {
                EffectCatalog.Set(_state.Content);
                Loc.SetOverrides(_state.Content.Help);
                ColorMarkup.SetScheme(_state.Content.Colors);
                EnsureChestsUnlocked();
                MigrateLegacySpawnEffectsUnlocked();
            }
        }

        public WorldState State
        {
            get { return _state; }
        }

        public DungeonMap Map
        {
            get { return _state.Map; }
        }

        public AreaMap Town
        {
            get { return _state.Town; }
        }

        public AreaMap Arena
        {
            get { return _state.Arena; }
        }

        public int CombatIntervalMs
        {
            get { return _state.CombatIntervalMs; }
        }

        /// <summary>Global aggression switch. Default off: monsters wait until a player uses kill or hit.</summary>
        public bool AggroEnabled
        {
            get { return _state.AggroEnabled; }
        }

        public IGameClock Clock
        {
            get { return _state.Clock; }
        }

        /// <summary>Optional AI_BYOK provider. Without it, advisor mode falls back to LocalAuto.</summary>
        public IDecisionProvider? AiProvider
        {
            get { return _state.AiProvider; }
            set { _state.AiProvider = value; }
        }

        public CommandResult Join(Character character)
        {
            if (character == null)
            {
                throw new ArgumentNullException(nameof(character));
            }

            lock (_state.Sync)
            {
                var result = new CommandResult();
                PlayerState existing;
                if (_state.Players.TryGetValue(character.Name, out existing) && existing.Online)
                {
                    if (existing.IsLinkDead)
                    {
                        existing.IsLinkDead = false;
                        existing.LinkDeadSinceMs = 0;
                        existing.LinkDeadGraceSeconds = 0;
                        existing.LastInputMs = _state.Clock.NowMs;
                        result.Add(existing.Name, Loc.IsChinese(Lang(existing)) ? "連線已恢復，回到原位置。" : "Reconnected seamlessly.");
                        AppendLook(result, existing);
                        return result;
                    }
                    result.Ok = false;
                    result.Add(character.Name, Loc.T(character.Lang, "login.alreadyOnline"));
                    return result;
                }

                ClampCharacter(character);
                RestoreLastPosition(character);
                var state = existing ?? new PlayerState();
                state.Character = character;
                state.Online = true;
                state.IsLinkDead = false;
                state.LinkDeadSinceMs = 0;
                state.LinkDeadGraceSeconds = 0;
                state.LastInputMs = _state.Clock.NowMs;
                state.BattleId = null;
                state.PartyId = null;
                state.PendingInvitePartyId = null;
                state.FollowTarget = null;
                state.Explored = new HashSet<string>(character.ExploredKeys ?? new List<string>());
                SyncMapPosition(state);
                Reveal(state);
                _state.Players[character.Name] = state;
                RestoreGod(state);

                result.Add(character.Name, Loc.F(Lang(state), "login.welcome", character.Name));
                AppendLook(result, state);
                result.Add(character.Name, Loc.F(Lang(state), "login.enterWorld", character.Name), MessageScope.OthersOnTile);
                return result;
            }
        }

        public CommandResult Leave(string name)
        {
            lock (_state.Sync)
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

                DesummonAllCompanions(player);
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
            lock (_state.Sync)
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
                var trimmed = (expanded ?? "").Trim();
                if (TryHandleAdminDebugCommand(result, player, trimmed))
                {
                    return result;
                }
                if (TryHandleIgnoreCommand(result, player, trimmed))
                {
                    return result;
                }
                if (trimmed.Equals("timezone", StringComparison.OrdinalIgnoreCase) || trimmed.StartsWith("timezone ", StringComparison.OrdinalIgnoreCase))
                {
                    HandleTimezoneCommand(result, player, trimmed.Length > 8 ? trimmed.Substring(8).Trim() : "");
                    return result;
                }
                if (trimmed.Equals("invoke", StringComparison.OrdinalIgnoreCase) || trimmed.StartsWith("invoke ", StringComparison.OrdinalIgnoreCase))
                {
                    HandleInvokeItem(result, player, trimmed.Length > 6 ? trimmed.Substring(6).Trim() : "");
                    return result;
                }
                Dispatch(result, player, CommandParser.Parse(expanded));
                return result;
            }
        }

        public CommandResult Execute(string name, ActionCommand command)
        {
            lock (_state.Sync)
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
                if (player.Character.Area == AreaKind.Town) EnsureValidTownPosition(player.Character);
                Dispatch(result, player, command);
                return result;
            }
        }

        /// <summary>Advance every LocalAuto / AI_BYOK player one step. The server calls this on a timer.</summary>
        public CommandResult TickAuto()
        {
            lock (_state.Sync)
            {
                var result = new CommandResult();
                TickAmbient(result);
                var snapshot = _state.Players.Values.Where(p => p.Online).Select(p => p.Name).ToList();
                foreach (var name in snapshot)
                {
                    var player = Find(name);
                    if (player == null || !player.Online)
                    {
                        continue;
                    }

                    if (player.Character.Mode == ControlMode.Manual)
                    {
                        if (player.AutoWalkSteps.Count > 0)
                        {
                            StepAutoWalk(result, player);
                        }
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
            lock (_state.Sync)
            {
                return Find(name);
            }
        }

        public Character? ExportCharacter(string name)
        {
            lock (_state.Sync)
            {
                var p = Find(name);
                if (p == null)
                {
                    return null;
                }

                PersistExplored(p);
                SyncBattleHp(p);
                p.Character.MapId = CurrentMapId(p);
                return p.Character;
            }
        }

        public List<string> OnlineNames()
        {
            lock (_state.Sync)
            {
                return _state.Players.Values.Where(p => p.Online).Select(p => p.Name).ToList();
            }
        }

        public MinimapSnapshot BuildSnapshot(string name)
        {
            lock (_state.Sync)
            {
                var player = Find(name);
                var snap = new MinimapSnapshot { PlayerName = name };
                if (player == null)
                {
                    return snap;
                }

                var c = player.Character;
                SyncMapPosition(player);
                Reveal(player);
                var mapId = CurrentMapId(player);
                snap.MapId = mapId;
                snap.Area = CurrentAreaName(player);
                snap.TownRoom = c.TownRoom.ToString();
                snap.X = c.X;
                snap.Y = c.Y;
                snap.Facing = Directions.ToGlyph(c.Facing);
                snap.Hp = c.Hp;
                snap.MaxHp = c.MaxHp;
                snap.Gold = c.Gold;
                snap.Mode = c.Mode.ToString();
                snap.OnlinePlayers = _state.Players.Values.Where(p => p.Online).Select(p => p.Name).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
                CurrentMapSize(player, out var width, out var height);
                snap.Width = width;
                snap.Height = height;

                for (var y = 0; y < height; y++)
                {
                    for (var x = 0; x < width; x++)
                    {
                        snap.Tiles.Add(BuildMapTileForPlayer(player, x, y));
                    }
                }

                foreach (var other in _state.Players.Values)
                {
                    if (other.Online && SameMap(player, other) &&
                        HasExplored(player, mapId, other.Character.X, other.Character.Y))
                    {
                        snap.Occupants.Add(new OccupantSnapshot
                        {
                            Name = other.Name,
                            X = other.Character.X,
                            Y = other.Character.Y,
                            Facing = Directions.ToGlyph(other.Character.Facing),
                            EntityType = "player"
                        });
                        if (other.Character.X == c.X && other.Character.Y == c.Y)
                        {
                            snap.Entities.Add(new EntitySnapshot
                            {
                                Name = other.Name,
                                Id = other.Name,
                                EntityType = "player",
                                X = other.Character.X,
                                Y = other.Character.Y
                            });
                        }
                    }
                }

                AppendVisibleEntities(snap, player);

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

                if (player.BattleId != null && _state.Battles.ContainsKey(player.BattleId))
                {
                    snap.Battle = ToBattleSnapshot(_state.Battles[player.BattleId]);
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
                ctx.TileHasChest = tile.HasUnopenedChest;
                ctx.TileHasLoot = tile.GroundItems.Count > 0 || tile.GroundGold > 0 ||
                    tile.Corpses.Any(c => c.Items.Count > 0 || c.Gold > 0) ||
                    tile.Chests.Any(c => c.Opened && !c.IsEmpty);
                ctx.TileHasMonsters = tile.HasMonsters;
                foreach (var d in Map.Exits(c.X, c.Y))
                {
                    int dx, dy;
                    Directions.Offset(d, out dx, out dy);
                    var nx = c.X + dx;
                    var ny = c.Y + dy;
                    var label = Loc.DirectionName("en", d);
                    if (!HasExplored(player, CurrentMapId(player), nx, ny))
                    {
                        ctx.VisibleExits.Insert(0, label);
                    }
                    else
                    {
                        ctx.VisibleExits.Add(label);
                    }
                }
            }

            if (player.BattleId != null && _state.Battles.ContainsKey(player.BattleId))
            {
                ctx.Battle = _state.Battles[player.BattleId];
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

            if (cmd.Type == ActionType.Attack && player.BattleId != null && _state.Battles.ContainsKey(player.BattleId))
            {
                var battle = _state.Battles[player.BattleId];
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
            if (command.Type != ActionType.AutoWalk)
            {
                CancelAutoWalk(player);
            }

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

            if (!string.IsNullOrWhiteSpace(command.Argument) &&
                (command.Type == ActionType.Attack || command.Type == ActionType.Look ||
                 command.Type == ActionType.Talk || command.Type == ActionType.Pickup))
            {
                var token = command.Argument.Trim().Split(' ')[0];
                if (token.Length > 0)
                {
                    player.LastTarget = token;
                }
            }

            TouchPlayerActivity(result, player, command.Type);
            if (player.PassingThrough && !IsActionAllowedWhilePassingThrough(command.Type))
            {
                var ptLang = Lang(player);
                result.Add(player.Name, Loc.IsChinese(ptLang)
                    ? "此格過於擁擠，你只是路過狀態，無法執行此動作，請先移動到空位！"
                    : "This tile is crowded — you are only passing through. Move to an open tile before doing that!");
                result.Ok = false;
                return;
            }
            if (TryWebOrCorpseCommand(result, player, command))
            {
                return;
            }

            switch (command.Type)
            {
                case ActionType.Consider:
                    HandleConsider(result, player, command.Argument);
                    break;
                case ActionType.Track:
                    HandleTrackCreature(result, player, command.Argument);
                    break;
                case ActionType.Look:
                    if (!TryLookTileOrHere(result, player, command.Argument) && !TryLookDirectionOrWall(result, player, command.Argument))
                        HandleLook(result, player, command.Argument);
                    break;
                case ActionType.Help:
                    result.Add(player.Name, TextRenderer.Help(Lang(player), command.Argument));
                    break;
                case ActionType.Status:
                case ActionType.Score:
                    result.Add(player.Name, RenderPlayerScore(player));
                    break;
                case ActionType.Hp:
                    result.Add(player.Name, Loc.F(Lang(player), "ok.hp", player.Character.Hp, player.Character.MaxHp));
                    break;
                case ActionType.Inventory:
                    result.Add(player.Name, TextRenderer.Inventory(player.Character, Lang(player)));
                    break;
                case ActionType.Who:
                    result.Add(player.Name, Loc.F(Lang(player), "ok.who", string.Join(", ", _state.Players.Values.Where(p => p.Online).OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).Select(p => FormatPlayerTag(Lang(player), p)))));
                    break;
                case ActionType.Map:
                    HandleAsciiMap(result, player, command.Argument);
                    break;
                case ActionType.OpenDoor:
                    HandleOpenDoor(result, player, command.Argument);
                    break;
                case ActionType.CloseDoor:
                    HandleCloseDoor(result, player, command.Argument);
                    break;
                case ActionType.UnlockDoor:
                    HandleUnlockDoor(result, player, command.Argument);
                    break;
                case ActionType.Disarm:
                    HandleDisarm(result, player, command.Argument);
                    break;
                case ActionType.Mark:
                    HandleMark(result, player, command.Argument);
                    break;
                case ActionType.Afk:
                    HandleAfk(result, player, command.Argument);
                    break;
                case ActionType.Shutdown:
                    HandleShutdown(result, player, command.Argument);
                    break;
                case ActionType.Profile:
                    HandleProfile(result, player, command.Argument);
                    break;
                case ActionType.Describe:
                    HandleDescribe(result, player, command.Argument);
                    break;
                case ActionType.Guild:
                    HandleGuild(result, player, command.Argument);
                    break;
                case ActionType.Affiliation:
                    HandleAffiliation(result, player, command.Argument);
                    break;
                case ActionType.Tracks:
                    HandleTracks(result, player, command.Argument);
                    break;
                case ActionType.Scry:
                    HandleScry(result, player, command.Argument);
                    break;
                case ActionType.SkillInfo:
                    HandleSkillInfo(result, player, command.Argument);
                    break;
                case ActionType.Skills:
                    HandleSkillsList(result, player);
                    break;
                case ActionType.Learn:
                case ActionType.Train:
                    HandleTrainSkill(result, player, command.Argument);
                    break;
                case ActionType.Apprentice:
                    HandleApprentice(result, player, command.Argument);
                    break;
                case ActionType.Summon:
                    HandleSummonCompanion(result, player, command.Argument);
                    break;
                case ActionType.DumpPlacements:
                    HandleDumpPlacements(result, player, command.Argument);
                    break;
                case ActionType.Stabilize:
                    HandleStabilizeSpace(result, player);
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
                case ActionType.AutoWalk:
                    HandleAutoWalk(result, player, command.Argument);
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
                case ActionType.TurnAround:
                    if (Directions.TryParse(command.Argument ?? "", out var faceTo))
                    {
                        TurnParty(result, player, faceTo);
                    }
                    else
                    {
                        HandleTurnAround(result, player);
                    }
                    break;
                case ActionType.EnterDungeon:
                    EnterDungeon(result, player);
                    break;
                case ActionType.LeaveDungeon:
                    var leaveVerb = (command.Raw ?? string.Empty).Trim().Split(' ')[0];
                    if (player.Character.Area == AreaKind.Town &&
                        !string.Equals(leaveVerb, "town", StringComparison.OrdinalIgnoreCase))
                        LeaveBuilding(result, player);
                    else
                        LeaveDungeon(result, player);
                    break;
                case ActionType.OpenChest:
                    OpenChest(result, player, command.Argument);
                    break;
                case ActionType.UnlockChest:
                    UnlockChest(result, player, command.Argument);
                    break;
                case ActionType.Cast:
                    CastSpell(result, player, command.Argument);
                    break;
                case ActionType.Socket:
                    SocketGem(result, player, command.Argument);
                    break;
                case ActionType.Unsocket:
                    UnsocketGem(result, player, command.Argument);
                    break;
                case ActionType.Read:
                    if (!TryReadTownReturnScroll(result, player, command.Argument)) ReadScroll(result, player, command.Argument);
                    break;
                case ActionType.Chance:
                    ShowChance(result, player, command.Argument);
                    break;
                case ActionType.Rescue:
                    RescueItem(result, player, command.Argument);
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
                case ActionType.Sell:
                    Sell(result, player, command.Argument);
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
                    if (!TryJoinTrainer(result, player, command.Argument))
                    {
                        AcceptInvite(result, player);
                    }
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
                case ActionType.Here:
                    HandleHere(result, player);
                    break;
                case ActionType.Npc:
                    HandleNpc(result, player, command.Argument);
                    break;
                case ActionType.Desc:
                    HandleDesc(result, player, command.Argument);
                    break;
                case ActionType.Reload:
                    HandleReload(result, player, command.Argument);
                    break;
                case ActionType.Color:
                    HandleColor(result, player, command.Argument);
                    break;
                case ActionType.Debug:
                    HandleDebug(result, player, command.Argument);
                    break;
                case ActionType.Ask:
                    HandleAsk(result, player, command.Argument);
                    break;
                case ActionType.Talk:
                    TalkNpc(result, player, command.Argument);
                    break;
                case ActionType.ClassAdmin:
                    HandleClassAdmin(result, player, command.Argument);
                    break;
                case ActionType.Button:
                    HandleButton(result, player, command.Argument);
                    break;
                case ActionType.Prompt:
                    HandlePrompt(result, player, command.Argument);
                    break;
                case ActionType.Feed:
                    HandleFeed(result, player, command.Argument);
                    break;
                case ActionType.Eat:
                    EatFood(result, player, command.Argument);
                    break;
                case ActionType.PartyChat:
                    PartyChat(result, player, command.Argument);
                    break;
                case ActionType.Search:
                    HandleSearchOrWallInteract(result, player, command.Argument);
                    break;
                case ActionType.SetAuto:
                    SetMode(result, player, string.Equals(command.Argument, "ai", StringComparison.OrdinalIgnoreCase) ||
                                           false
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
            return _state.Players.TryGetValue(name, out state) ? state : null;
        }

        private List<string> OnlineNamesUnlocked()
        {
            return _state.Players.Values.Where(p => p.Online).Select(p => p.Name).ToList();
        }

        private List<PlayerState> OnlinePlayers()
        {
            return _state.Players.Values.Where(p => p.Online).ToList();
        }

        private static string Lang(PlayerState player)
        {
            return Loc.Normalize(player.Character.Lang);
        }

        private static void ClampCharacter(Character c)
        {
            if (c.MaxHp < 1) c.MaxHp = 36;
            if (c.Hp < 1) c.Hp = 1;
            if (c.Hp > c.MaxHp + c.GearHpBonus) c.Hp = c.MaxHp + c.GearHpBonus;
            if (c.Deaths < 0) c.Deaths = 0;
            if (c.Level < 1) c.Level = 1;
            if (c.Inventory == null) c.Inventory = new List<Item>();
            if (c.Buttons == null) c.Buttons = new List<CustomButton>();
            c.Aliases = CopyAliases(c.Aliases);
            c.ExploredKeys = MapIds.MigrateKeys(c.ExploredKeys);
            c.Lang = Loc.Normalize(c.Lang);
            CharacterStats.Ensure(c);
            foreach (var item in c.Inventory)
            {
                EffectRuntime.RecomputeItem(item);
            }

            if (c.Weapon != null) EffectRuntime.RecomputeItem(c.Weapon);
            if (c.Armor != null) EffectRuntime.RecomputeItem(c.Armor);
            c.GearHpBonus = EffectRuntime.GearHpBonus(c.Armor);
            if (!Enum.IsDefined(typeof(Direction), c.Facing))
            {
                c.Facing = Direction.North;
            }
        }

        /// <summary>Put a returning character on the saved map tile, or town square if that place is gone.</summary>
        private void RestoreLastPosition(Character c)
        {
            var savedMapId = (c.MapId ?? "").Trim();
            var mapId = savedMapId;
            if (mapId.Length == 0)
            {
                if (c.Area == AreaKind.Dungeon)
                {
                    mapId = MapIds.Dungeon(1);
                }
                else if (c.TownRoom == TownRoom.Arena)
                {
                    mapId = MapIds.Arena;
                }
                else
                {
                    mapId = MapIds.Town;
                }
            }

            if (string.Equals(mapId, MapIds.Dungeon(1), StringComparison.OrdinalIgnoreCase) && Map.Walkable(c.X, c.Y))
            {
                c.Area = AreaKind.Dungeon;
                c.MapId = MapIds.Dungeon(1);
                return;
            }

            if (string.Equals(mapId, MapIds.Arena, StringComparison.OrdinalIgnoreCase))
            {
                c.Area = AreaKind.Town;
                c.TownRoom = TownRoom.Arena;
                if (!Arena.InBounds(c.X, c.Y) || !Arena[c.X, c.Y].Walkable)
                {
                    c.X = Arena.StartX;
                    c.Y = Arena.StartY;
                }

                c.MapId = MapIds.Arena;
                return;
            }

            if (string.Equals(mapId, MapIds.Town, StringComparison.OrdinalIgnoreCase))
            {
                TownRoom room;
                if (savedMapId.Length > 0 && TryTownRoomAt(c.X, c.Y, out room))
                {
                    c.Area = AreaKind.Town;
                    c.TownRoom = room;
                    c.MapId = MapIds.Town;
                    return;
                }

                if (c.TownRoom != TownRoom.Arena)
                {
                    c.Area = AreaKind.Town;
                    PlaceTownCoordinates(c);
                    c.MapId = MapIds.Town;
                    return;
                }
            }

            SendToTownSquare(c);
        }

        private void SendToTownSquare(Character c)
        {
            c.Area = AreaKind.Town;
            c.TownRoom = TownRoom.Square;
            c.Facing = Direction.North;
            PlaceTownCoordinates(c);
            c.MapId = MapIds.Town;
        }

        private static void PersistExplored(PlayerState player)
        {
            player.Character.ExploredKeys = MapIds.MigrateKeys(player.Explored);
        }

        internal string CurrentMapId(PlayerState player)
        {
            if (player.Character.Area == AreaKind.Dungeon)
            {
                return MapIds.Dungeon(1);
            }

            if (!string.IsNullOrWhiteSpace(player.Character.TownMapId))
            {
                return player.Character.TownMapId;
            }

            if (player.Character.TownRoom == TownRoom.Arena)
            {
                return MapIds.Arena;
            }

            return MapIds.Town;
        }

        private static string CurrentAreaName(PlayerState player)
        {
            if (player.Character.Area == AreaKind.Dungeon)
            {
                return "dungeon";
            }

            if (string.Equals(player.Character.TownMapId, MapIds.Arena, StringComparison.OrdinalIgnoreCase) ||
                player.Character.TownRoom == TownRoom.Arena)
            {
                return "arena";
            }

            return "town";
        }

        private void CurrentMapSize(PlayerState player, out int width, out int height)
        {
            if (player.Character.Area == AreaKind.Dungeon)
            {
                width = Map.Width;
                height = Map.Height;
                return;
            }

            var area = CurrentAreaMap(player);
            width = area.Width;
            height = area.Height;
        }

        internal AreaMap CurrentAreaMap(PlayerState player)
        {
            return _state.GetAreaMap(CurrentMapId(player)) ?? Town;
        }

        private static bool HasExplored(PlayerState player, string mapId, int x, int y)
        {
            return player.Explored.Contains(MapIds.ExploreKey(mapId, x, y));
        }

        private bool SameMap(PlayerState a, PlayerState b)
        {
            return string.Equals(CurrentMapId(a), CurrentMapId(b), StringComparison.Ordinal);
        }

        private void SyncMapPosition(PlayerState player)
        {
            if (player.Character.Area == AreaKind.Town)
            {
                EnsureValidTownPosition(player.Character);
            }
        }

        private void PlaceTownCoordinates(Character character)
        {
            PlaceAtTownLandmark(character, character.TownRoom);
        }

        /// <summary>Which entity categories the map reveals on a dungeon tile.</summary>
        private sealed class MapEntityPermissions
        {
            public bool Monsters;
            public bool Npcs;
            public bool Players;
            public bool Party;
            public bool Chests;
            public bool Loot;
        }

        /// <summary>Builds the map tile with the map's exploration and distance rules.</summary>
        private MinimapTile BuildMapTileForPlayer(PlayerState player, int x, int y, MapEntityPermissions? permissions = null)
        {
            var c = player.Character;
            var explored = HasExplored(player, CurrentMapId(player), x, y);
            var visible = explored && Directions.Manhattan(c.X, c.Y, x, y) <= 3;
            return BuildTileSnapshot(player, x, y, explored, visible, permissions);
        }

        private MinimapTile BuildTileSnapshot(PlayerState player, int x, int y, bool explored, bool visible, MapEntityPermissions? permissions = null)
        {
            var tile = new MinimapTile
            {
                X = x,
                Y = y,
                Explored = explored,
                Visible = visible,
                Kind = "unknown",
                OccupantCount = visible ? CountOnCurrentMap(player, x, y) : 0
            };

            if (!explored)
            {
                return tile;
            }

            if (player.Character.Area == AreaKind.Dungeon)
            {
                var dungeon = Map[x, y];
                tile.Kind = KindName(dungeon);
                var isCurrentTile = (x == player.Character.X && y == player.Character.Y);
                var mapReveal = IsMapRevealEnabled(MapIds.Dungeon(1));
                var canSeeMonsters = isCurrentTile || mapReveal || CanSenseDynamicOnTile(player, x, y, "monster", out var monSense);
                var canSeeChests = isCurrentTile || mapReveal || CanSenseDynamicOnTile(player, x, y, "chest", out var chestSense);
                var canSeeOthers = isCurrentTile || mapReveal || CanSenseDynamicOnTile(player, x, y, "player", out var plSense);
                if (!isCurrentTile && !mapReveal)
                {
                    if (CanSenseDynamicOnTile(player, x, y, "monster", out var ms) && dungeon.HasMonsters) tile.SensedBy = ms;
                    else if (CanSenseDynamicOnTile(player, x, y, "chest", out var cs) && dungeon.HasUnopenedChest) tile.SensedBy = cs;
                    else if (CanSenseDynamicOnTile(player, x, y, "player", out var ps)) tile.SensedBy = ps;
                }

                tile.HasMonster = visible && canSeeMonsters && dungeon.HasMonsters;
                tile.HasChest = visible && canSeeChests && dungeon.HasUnopenedChest;
                tile.HasLoot = visible && (isCurrentTile || mapReveal) && (dungeon.GroundItems.Count > 0 || dungeon.GroundGold > 0 ||
                    dungeon.Corpses.Any(c => c.Items.Count > 0 || c.Gold > 0) ||
                    dungeon.Chests.Any(c => c.Opened && !c.IsEmpty));
                tile.Depth = dungeon.Depth;
                var nowEdgeMs = _state.Clock.NowMs;
                var eN = Map.GetEdge(x, y, Direction.North);
                var eS = Map.GetEdge(x, y, Direction.South);
                var eE = Map.GetEdge(x, y, Direction.East);
                var eW = Map.GetEdge(x, y, Direction.West);
                // Map memory rule: door open/closed/locked state is only shown if currently perceived (current tile); otherwise static "door"
                string StaticAwareEdge(TileEdge ed)
                {
                    var code = ed.SnapshotCode(IsSecretEdgeDiscovered(player, ed), nowEdgeMs);
                    if (!isCurrentTile && !mapReveal && code.StartsWith("door-", StringComparison.Ordinal)) return "door";
                    return code;
                }
                tile.EdgeN = StaticAwareEdge(eN);
                tile.EdgeS = StaticAwareEdge(eS);
                tile.EdgeE = StaticAwareEdge(eE);
                tile.EdgeW = StaticAwareEdge(eW);
                tile.WallN = tile.EdgeN == "wall";
                tile.WallS = tile.EdgeS == "wall";
                tile.WallE = tile.EdgeE == "wall";
                tile.WallW = tile.EdgeW == "wall";
                if (visible)
                {
                    tile.VisibleStates = CollectVisibleStatesForTile(player, x, y);
                }

                var nowMs = _state.Clock.NowMs;
                var activeEff = (isCurrentTile || mapReveal) ? dungeon.TileEffects.FirstOrDefault(e => e != null && e.ExpiresAtMs > nowMs) : dungeon.TileEffects.FirstOrDefault(e => e != null && e.ExpiresAtMs > nowMs && string.Equals(e.Caster, player.Name, StringComparison.OrdinalIgnoreCase));
                var foggy = dungeon.TileEffects.Any(e => e != null && e.ExpiresAtMs > nowMs && string.Equals(e.SkillId, "fog", StringComparison.OrdinalIgnoreCase));
                if (activeEff != null)
                {
                    var sdef = EffectCatalog.SpatialSkills.Find(activeEff.SkillId);
                    if (sdef != null)
                    {
                        tile.EffectGlyph = sdef.MapGlyph;
                        tile.EffectColor = sdef.Color;
                        tile.EffectName = Loc.IsChinese(Lang(player)) ? sdef.Zh : sdef.En;
                    }
                }

                var currentDungeon = x == player.Character.X && y == player.Character.Y;
                var shared = permissions ?? new MapEntityPermissions();
                shared.Monsters = visible && !foggy && canSeeMonsters;
                shared.Npcs = currentDungeon || (visible && !foggy && mapReveal);
                shared.Players = visible && !foggy && canSeeOthers;
                shared.Party = visible && !foggy;
                shared.Chests = (currentDungeon || (visible && !foggy)) && canSeeChests;
                shared.Loot = visible && (isCurrentTile || mapReveal);

                if (visible && !foggy)
                {
                    tile.MonsterCount = shared.Monsters ? dungeon.Monsters.Count(m => !string.Equals(m.Kind, "npc", StringComparison.OrdinalIgnoreCase)) : 0;
                    CountPlayersOnTile(player, x, y, out var pCount, out var partyCount);
                    tile.PlayerCount = shared.Players ? pCount : 0;
                    tile.PartyCount = shared.Party ? partyCount : 0;
                    if (!isCurrentTile && !mapReveal && !canSeeMonsters && !canSeeOthers && partyCount == 0)
                    {
                        tile.OccupantCount = 0;
                    }
                }
                else if (foggy)
                {
                    tile.HasMonster = false;
                    tile.OccupantCount = 0;
                }

                tile.NpcCount = shared.Npcs ? dungeon.Npcs.Count : 0;
                if (currentDungeon || (visible && !foggy))
                {
                    tile.ChestCount = shared.Chests ? dungeon.Chests.Count : 0;
                    tile.EntitySummary = ColorMarkup.Strip(MapEntitiesLine(player, x, y, Lang(player)));
                }

                if (visible && !foggy && dungeon.HasMonsters) tile.EntityType = "monster";
                else if (visible && !foggy && dungeon.Npcs.Count > 0) tile.EntityType = "npc";
                else if (visible && dungeon.GroundItems.Count > 0) tile.EntityType = "item";

                return tile;
            }

            var am = CurrentAreaMap(player);
            var areaTile = am[x, y];
            tile.Kind = AreaMap.KindName(areaTile);
            var zhMap = Loc.IsChinese(Lang(player));
            if (!string.IsNullOrWhiteSpace(areaTile.LandmarkId))
            {
                tile.TownName = zhMap ? areaTile.ZhLabel : areaTile.Label;
            }
            else if (areaTile.Kind == AreaTileKind.Building && !string.IsNullOrWhiteSpace(areaTile.Label))
            {
                tile.TownName = zhMap ? areaTile.ZhLabel : areaTile.Label;
            }
            else if (!string.IsNullOrWhiteSpace(areaTile.ObjectName))
            {
                tile.TownName = zhMap ? areaTile.ObjectZhName : areaTile.ObjectName;
            }
            var nowAreaMs = _state.Clock.NowMs;
            var aN = am.GetEdge(x, y, Direction.North);
            var aS = am.GetEdge(x, y, Direction.South);
            var aE = am.GetEdge(x, y, Direction.East);
            var aW = am.GetEdge(x, y, Direction.West);
            tile.EdgeN = aN.SnapshotCode(IsSecretEdgeDiscovered(player, aN), nowAreaMs);
            tile.EdgeS = aS.SnapshotCode(IsSecretEdgeDiscovered(player, aS), nowAreaMs);
            tile.EdgeE = aE.SnapshotCode(IsSecretEdgeDiscovered(player, aE), nowAreaMs);
            tile.EdgeW = aW.SnapshotCode(IsSecretEdgeDiscovered(player, aW), nowAreaMs);
            tile.WallN = tile.EdgeN == "wall";
            tile.WallS = tile.EdgeS == "wall";
            tile.WallE = tile.EdgeE == "wall";
            tile.WallW = tile.EdgeW == "wall";
            if (visible)
            {
                tile.VisibleStates = CollectVisibleStatesForTile(player, x, y);
            }
            if (visible)
            {
                CountPlayersOnTile(player, x, y, out var pCount, out var partyCount);
                tile.PlayerCount = pCount;
                tile.PartyCount = partyCount;
            }

            // Town and arena are small public maps: show entities in every known room.
            var areaMapId = CurrentMapId(player);
            if (visible || IsMapRevealEnabled(areaMapId))
            {
                tile.Visible = true;
                CountPlayersOnTile(player, x, y, out var townPlayers, out var townParty);
                tile.PlayerCount = townPlayers;
                tile.PartyCount = townParty;
                tile.OccupantCount = CountOnCurrentMap(player, x, y);
                var areaMonsters = AreaMonstersAt(areaMapId, x, y);
                var areaChests = AreaChestsAt(areaMapId, x, y);
                tile.NpcCount = AreaNpcsAt(areaMapId, x, y).Count;
                tile.MonsterCount = areaMonsters.Count;
                tile.HasMonster = areaMonsters.Count > 0;
                tile.HasChest = areaChests.Any(ch => !ch.Opened);
                tile.ChestCount = areaChests.Count;
                if (TryMapTownRoom(areaMapId, x, y, out var room))
                {
                    tile.HasLoot = _state.TownGround[room].Count > 0 || _state.TownGold[room] > 0;
                }

                tile.EntityType = tile.MonsterCount > 0 ? "monster" : tile.NpcCount > 0 ? "npc" : "";
                tile.EntitySummary = ColorMarkup.Strip(MapEntitiesLine(player, x, y, Lang(player)));
            }

            return tile;
        }

        private void CountPlayersOnTile(PlayerState viewer, int x, int y, out int otherPlayers, out int partyMembers)
        {
            otherPlayers = 0;
            partyMembers = 0;
            foreach (var o in _state.Players.Values)
            {
                if (!o.Online || ReferenceEquals(o, viewer) || !SameMap(viewer, o)) continue;
                if (o.Character.X != x || o.Character.Y != y) continue;
                if (!string.IsNullOrEmpty(viewer.PartyId) && viewer.PartyId == o.PartyId) partyMembers++;
                else otherPlayers++;
            }
        }

        private static bool TryTownRoomAt(int x, int y, out TownRoom room)
        {
            if (x == 1 && y == 3)
            {
                room = TownRoom.Square;
                return true;
            }

            if (x == 1 && y == 1)
            {
                room = TownRoom.Tavern;
                return true;
            }

            if (x == 5 && y == 3)
            {
                room = TownRoom.DungeonGate;
                return true;
            }

            if (x == 3 && y == 3) { room = TownRoom.Hall; return true; }
            if (x == 5 && y == 4) { room = TownRoom.Tower; return true; }
            if (x == 1 && y == 4) { room = TownRoom.Alley; return true; }
            if (x == 3 && y == 1) { room = TownRoom.Temple; return true; }
            if (x == 3 && y == 4) { room = TownRoom.Lodge; return true; }
            if (x == 5 && y == 1) { room = TownRoom.Stage; return true; }

            room = TownRoom.Square;
            return false;
        }

        private void AppendVisibleEntities(MinimapSnapshot snap, PlayerState player)
        {
            var c = player.Character;
            if (c.Area == AreaKind.Dungeon)
            {
                var tile = Map[c.X, c.Y];
                foreach (var monster in tile.Monsters)
                {
                    snap.Entities.Add(new EntitySnapshot
                    {
                        Name = string.IsNullOrWhiteSpace(monster.Name) ? monster.TemplateId : monster.Name,
                        Id = EntityLabel.CreatureId(monster),
                        EntityType = "monster",
                        X = c.X,
                        Y = c.Y
                    });
                }

                foreach (var npc in tile.Npcs)
                {
                    snap.Entities.Add(new EntitySnapshot
                    {
                        Name = npc.Name,
                        Id = EntityLabel.CreatureId(npc),
                        EntityType = "npc",
                        X = c.X,
                        Y = c.Y
                    });
                }

                foreach (var item in tile.GroundItems)
                {
                    snap.Entities.Add(new EntitySnapshot
                    {
                        Name = item.Name,
                        Id = EntityLabel.ItemId(item),
                        EntityType = "item",
                        X = c.X,
                        Y = c.Y
                    });
                }

                foreach (var corpse in tile.Corpses)
                {
                    snap.Entities.Add(new EntitySnapshot
                    {
                        Name = corpse.Name,
                        Id = string.IsNullOrWhiteSpace(corpse.TemplateId) ? "corpse" : corpse.TemplateId,
                        EntityType = "corpse",
                        X = c.X,
                        Y = c.Y
                    });
                    foreach (var item in corpse.Items)
                    {
                        snap.Entities.Add(new EntitySnapshot
                        {
                            Name = item.Name,
                            Id = EntityLabel.ItemId(item),
                            EntityType = "item",
                            X = c.X,
                            Y = c.Y
                        });
                    }
                }

                return;
            }

            foreach (var npc in NpcsHere(player))
            {
                snap.Entities.Add(new EntitySnapshot
                {
                    Name = npc.Name,
                    Id = EntityLabel.CreatureId(npc),
                    EntityType = "npc",
                    X = c.X,
                    Y = c.Y
                });
            }

            AppendTownMapEntities(snap, player);
        }

        private int CountOnCurrentMap(PlayerState player, int x, int y)
        {
            if (player.Character.Area == AreaKind.Dungeon)
            {
                return CountOnTile(x, y);
            }

            return _state.Players.Values.Count(p =>
                p.Online && SameMap(player, p) && p.Character.X == x && p.Character.Y == y);
        }

        private static string KindName(DungeonTile tile)
        {
            switch (tile.Kind)
            {
                case TileKind.Wall: return "wall";
                case TileKind.Start: return "start";
                case TileKind.Exit: return "exit";
                case TileKind.Chest: return tile.HasUnopenedChest ? "chest" : "floor";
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
                    Acted = _state.Clock.NowMs < u.NextAttackMs,
                    Owner = u.OwnerPlayerName,
                    EntityType = u.IsMonster ? "monster" : "player",
                    TargetId = u.IsMonster ? (string.IsNullOrEmpty(u.TemplateId) ? "goblin" : u.TemplateId) : (u.OwnerPlayerName ?? u.DisplayName)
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
