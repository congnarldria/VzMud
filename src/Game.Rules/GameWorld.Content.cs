using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Core
{
    public sealed partial class GameWorld
    {
        public HashSet<string> Admins
        {
            get { return _state.Admins; }
        }

        public HashSet<string> BotPlayers
        {
            get { return _state.BotPlayers; }
        }

        public IContentStore? ContentStore
        {
            get { return _state.ContentStore; }
            set { _state.ContentStore = value; }
        }

        public IAssistantBridge? Bridge
        {
            get { return _state.Bridge; }
            set { _state.Bridge = value; }
        }

        public Action<string>? AdminNotice
        {
            get { return _state.AdminNotice; }
            set { _state.AdminNotice = value; }
        }

        public Func<string?>? CodeReload
        {
            get { return _state.CodeReload; }
            set { _state.CodeReload = value; }
        }

        public ContentPack Content
        {
            get { return _state.Content; }
        }

        public string? ApplyContent(ContentPack pack)
        {
            lock (_state.Sync)
            {
                return ApplyContentUnlocked(pack);
            }
        }

        public string? ReloadContent()
        {
            lock (_state.Sync)
            {
                return ReloadContentUnlocked();
            }
        }

        private string? ReloadContentUnlocked()
        {
            if (ContentStore == null)
            {
                return "No content folder is configured.";
            }

            try
            {
                var pack = ContentStore.Load();
                var error = pack.Validate();
                if (error != null)
                {
                    return error;
                }

                return ApplyContentUnlocked(pack);
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        private string? ApplyContentUnlocked(ContentPack pack)
        {
            EffectCatalog.QuirkyStatuses = pack.QuirkyStatuses ?? QuirkyStatusCatalog.CreateDefault();
            var error = pack.Validate();
            if (error != null)
            {
                return error;
            }

            _state.Content = pack;
            ApplyTownGridUnlocked(pack.TownGrid);
            EffectCatalog.Set(pack);
            Loc.SetOverrides(pack.Help);
            ColorMarkup.SetScheme(pack.Colors);
            EnsureChestsUnlocked();
            RebuildPlacementsUnlocked();
            return null;
        }

        private void RebuildPlacementsUnlocked()
        {
            for (var y = 0; y < Map.Height; y++)
            {
                for (var x = 0; x < Map.Width; x++)
                {
                    Map[x, y].Monsters.Clear();
                    Map[x, y].Npcs.Clear();
                }
            }

            _state.LiveNpcs.Clear();
            _state.LivePlacement.Clear();
            foreach (var placement in _state.Content.Placements)
            {
                RemapLegacyPlacementUnlocked(placement);
                var depth = 1;
                if (string.Equals(placement.MapId, MapIds.Dungeon(1), StringComparison.OrdinalIgnoreCase) &&
                    Map.InBounds(placement.X, placement.Y))
                {
                    depth = Map[placement.X, placement.Y].Depth;
                }

                var spawn = _state.Content.Spawn(placement, depth);
                RollSpawn(spawn);
                _state.LiveNpcs.Add(spawn);
                _state.LivePlacement[placement.Id] = placement;

                if (string.Equals(placement.MapId, MapIds.Dungeon(1), StringComparison.OrdinalIgnoreCase) &&
                    Map.InBounds(placement.X, placement.Y) && Map[placement.X, placement.Y].Walkable)
                {
                    if (string.Equals(spawn.Kind, "npc", StringComparison.OrdinalIgnoreCase))
                    {
                        Map[placement.X, placement.Y].Npcs.Add(spawn);
                    }
                    else
                    {
                        Map[placement.X, placement.Y].Monsters.Add(spawn);
                    }
                }
            }

            foreach (var deadId in _state.DeadPlacements.ToList())
            {
                if (!_state.LivePlacement.ContainsKey(deadId))
                {
                    _state.DeadPlacements.Remove(deadId);
                    _state.RespawnAt.Remove(deadId);
                    continue;
                }

                RemovePlacementFromMapUnlocked(deadId);
            }
        }

        private void RemovePlacementFromMapUnlocked(string placementId)
        {
            _state.LiveNpcs.RemoveAll(n =>
                string.Equals(n.PlacementId, placementId, StringComparison.OrdinalIgnoreCase) &&
                _state.LivePlacement.TryGetValue(placementId, out var deadPlacement) &&
                (string.Equals(deadPlacement.MapId, MapIds.Town, StringComparison.OrdinalIgnoreCase) ||
                 deadPlacement.MapId.StartsWith("town:", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(deadPlacement.MapId, MapIds.Arena, StringComparison.OrdinalIgnoreCase)));

            for (var y = 0; y < Map.Height; y++)
            {
                for (var x = 0; x < Map.Width; x++)
                {
                    Map[x, y].Monsters.RemoveAll(m => string.Equals(m.PlacementId, placementId, StringComparison.OrdinalIgnoreCase));
                    Map[x, y].Npcs.RemoveAll(m => string.Equals(m.PlacementId, placementId, StringComparison.OrdinalIgnoreCase));
                }
            }
        }

        private bool IsAdmin(PlayerState player)
        {
            return Admins.Contains(player.Name);
        }

        private bool IsBotPlayer(PlayerState player)
        {
            return BotPlayers.Contains(player.Name);
        }

        private void HandleHere(CommandResult result, PlayerState player)
        {
            if (!RequireAdmin(result, player))
            {
                return;
            }

            SyncMapPosition(player);
            result.Add(player.Name, Loc.F(Lang(player), "ok.here", CurrentMapId(player), player.Character.X, player.Character.Y));
        }

        private void HandleReload(CommandResult result, PlayerState player, string argument)
        {
            if (!RequireAdmin(result, player))
            {
                return;
            }

            if (string.Equals((argument ?? "").Trim(), "code", StringComparison.OrdinalIgnoreCase))
            {
                HandleReloadCode(result, player);
                return;
            }

            var error = ReloadContentUnlocked();
            if (error != null)
            {
                result.Add(player.Name, Loc.F(Lang(player), "error.reload", error));
                result.Ok = false;
                NotifyAdmins(Loc.F("en", "error.reload", error));
                return;
            }

            result.Add(player.Name, Loc.T(Lang(player), "ok.reload"));
        }

        private void HandleReloadCode(CommandResult result, PlayerState player)
        {
            var reload = CodeReload;
            if (reload == null)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.codeReloadOff"));
                result.Ok = false;
                return;
            }

            var error = reload();
            if (!string.IsNullOrEmpty(error))
            {
                result.Add(player.Name, Loc.F(Lang(player), "error.codeReload", error));
                result.Ok = false;
                NotifyAdmins(Loc.F("en", "error.codeReload", error));
                return;
            }

            result.Add(player.Name, Loc.T(Lang(player), "ok.codeReload"));
        }

        private void HandleColor(CommandResult result, PlayerState player, string argument)
        {
            var value = (argument ?? "").Trim().ToLowerInvariant();
            if (value == "on" || value == "1" || value == "true")
            {
                player.Character.ColorEnabled = true;
            }
            else if (value == "off" || value == "0" || value == "false")
            {
                player.Character.ColorEnabled = false;
            }
            else if (value.Length == 0)
            {
                result.Add(player.Name, Loc.F(Lang(player), "ok.color", player.Character.ColorEnabled ? "on" : "off"));
                return;
            }
            else
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.colorSyntax"));
                result.Ok = false;
                return;
            }

            result.Add(player.Name, Loc.F(Lang(player), "ok.color", player.Character.ColorEnabled ? "on" : "off"));
        }

        private void HandleNpc(CommandResult result, PlayerState player, string argument)
        {
            if (!RequireAdmin(result, player))
            {
                return;
            }

            string verb;
            string rest;
            SplitFirst(argument, out verb, out rest);
            if (string.Equals(verb, "list", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(verb))
            {
                ListNpcsHere(result, player);
                return;
            }

            if (string.Equals(verb, "add", StringComparison.OrdinalIgnoreCase))
            {
                AddNpcHere(result, player, rest);
                return;
            }

            if (string.Equals(verb, "remove", StringComparison.OrdinalIgnoreCase))
            {
                RemoveNpc(result, player, rest);
                return;
            }

            result.Add(player.Name, Loc.T(Lang(player), "error.npcSyntax"));
            result.Ok = false;
        }

        private void HandleDesc(CommandResult result, PlayerState player, string argument)
        {
            if (!RequireAdmin(result, player))
            {
                return;
            }

            string verb;
            string text;
            SplitFirst(argument, out verb, out text);
            if (!string.Equals(verb, "here", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(text))
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.descSyntax"));
                result.Ok = false;
                return;
            }

            SyncMapPosition(player);
            var mapId = CurrentMapId(player);
            RoomOverride? found = null;
            foreach (var room in _state.Content.Rooms)
            {
                if (!string.Equals(room.MapId, mapId, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (player.Character.Area == AreaKind.Town && player.Character.TownRoom != TownRoom.Arena &&
                    string.Equals(room.Room, TownRoomKey(player.Character.TownRoom), StringComparison.OrdinalIgnoreCase))
                {
                    found = room;
                    break;
                }

                if (room.X == player.Character.X && room.Y == player.Character.Y)
                {
                    found = room;
                    break;
                }
            }

            if (found == null)
            {
                found = new RoomOverride { MapId = mapId };
                if (player.Character.Area == AreaKind.Town && player.Character.TownRoom != TownRoom.Arena)
                {
                    found.Room = TownRoomKey(player.Character.TownRoom);
                }
                else
                {
                    found.X = player.Character.X;
                    found.Y = player.Character.Y;
                }

                _state.Content.Rooms.Add(found);
            }

            found.Description = text.Trim();
            found.Custom = true;
            PersistRooms(result, player);
            result.Add(player.Name, Loc.T(Lang(player), "ok.desc"));
        }

        private void HandleAsk(CommandResult result, PlayerState player, string text)
        {
            if (TryAskTrainer(result, player, text))
            {
                return;
            }

            if (!IsBotPlayer(player))
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.askDenied"));
                result.Ok = false;
                return;
            }

            if (string.IsNullOrWhiteSpace(text))
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.askSyntax"));
                result.Ok = false;
                return;
            }

            var now = _state.Clock.NowMs;
            if (player.LastAskMs > 0 && now - player.LastAskMs < 5000)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.askRate"));
                result.Ok = false;
                return;
            }

            if (Bridge == null)
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.bridgeMissing"));
                result.Ok = false;
                return;
            }

            SyncMapPosition(player);
            player.LastAskMs = now;
            var request = new AskRequest
            {
                Id = Guid.NewGuid().ToString("N"),
                Ts = DateTime.UtcNow.ToString("o"),
                Player = player.Name,
                Text = text.Trim(),
                Map = CurrentMapId(player),
                X = player.Character.X,
                Y = player.Character.Y,
                Level = player.Character.Level,
                Hp = player.Character.Hp
            };
            result.Add(player.Name, Bridge.Ask(request));
        }

        private void ListNpcsHere(CommandResult result, PlayerState player)
        {
            var here = NpcsHere(player);
            if (here.Count == 0)
            {
                result.Add(player.Name, Loc.T(Lang(player), "ok.npcNone"));
                return;
            }

            var lines = here.Select(n => n.PlacementId + "  " + n.Name + "  (" + n.TemplateId + ", " + n.Kind + ")");
            result.Add(player.Name, Loc.F(Lang(player), "ok.npcList", string.Join("\n", lines)));
        }

        private void AddNpcHere(CommandResult result, PlayerState player, string argument)
        {
            string templateId;
            string name;
            SplitFirst(argument, out templateId, out name);
            if (string.IsNullOrWhiteSpace(templateId))
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.npcSyntax"));
                result.Ok = false;
                return;
            }

            if (_state.Content.FindTemplate(templateId) == null)
            {
                result.Add(player.Name, Loc.F(Lang(player), "error.npcTemplate", templateId));
                result.Ok = false;
                return;
            }

            SyncMapPosition(player);
            var placement = new NpcPlacement
            {
                Id = templateId.ToLowerInvariant() + "-" + Guid.NewGuid().ToString("N").Substring(0, 8),
                TemplateId = templateId,
                Name = name ?? "",
                MapId = CurrentMapId(player),
                X = player.Character.X,
                Y = player.Character.Y
            };
            _state.Content.Placements.Add(placement);
            PersistPlacements(result, player);
            RebuildPlacementsUnlocked();
            result.Add(player.Name, Loc.F(Lang(player), "ok.npcAdd", placement.Id, placement.MapId, placement.X, placement.Y));
        }

        private void RemoveNpc(CommandResult result, PlayerState player, string id)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                result.Add(player.Name, Loc.T(Lang(player), "error.npcSyntax"));
                result.Ok = false;
                return;
            }

            var match = _state.Content.Placements.FirstOrDefault(p =>
                string.Equals(p.Id, id.Trim(), StringComparison.OrdinalIgnoreCase) ||
                p.Id.StartsWith(id.Trim(), StringComparison.OrdinalIgnoreCase));
            if (match == null)
            {
                result.Add(player.Name, Loc.F(Lang(player), "error.npcMissing", id.Trim()));
                result.Ok = false;
                return;
            }

            _state.Content.Placements.Remove(match);
            PersistPlacements(result, player);
            RebuildPlacementsUnlocked();
            result.Add(player.Name, Loc.F(Lang(player), "ok.npcRemove", match.Id));
        }

        private void PersistPlacements(CommandResult result, PlayerState player)
        {
            if (ContentStore == null)
            {
                return;
            }

            try
            {
                ContentStore.SavePlacements(_state.Content.Placements);
            }
            catch (Exception ex)
            {
                result.Add(player.Name, Loc.F(Lang(player), "error.contentWrite", ex.Message));
                result.Ok = false;
            }
        }

        private void PersistRooms(CommandResult result, PlayerState player)
        {
            if (ContentStore == null)
            {
                return;
            }

            try
            {
                ContentStore.SaveRooms(_state.Content.Rooms);
            }
            catch (Exception ex)
            {
                result.Add(player.Name, Loc.F(Lang(player), "error.contentWrite", ex.Message));
                result.Ok = false;
            }
        }

        private bool RequireAdmin(CommandResult result, PlayerState player)
        {
            if (IsAdmin(player))
            {
                return true;
            }

            result.Add(player.Name, Loc.T(Lang(player), "error.notAdmin"));
            result.Ok = false;
            return false;
        }

        private void NotifyAdmins(string text)
        {
            var notice = AdminNotice;
            if (notice != null)
            {
                notice(text);
            }
        }

        private List<MonsterSpawn> NpcsHere(PlayerState player)
        {
            SyncMapPosition(player);
            var mapId = CurrentMapId(player);
            var list = new List<MonsterSpawn>();
            foreach (var spawn in _state.LiveNpcs)
            {
                NpcPlacement placement;
                if (!_state.LivePlacement.TryGetValue(spawn.PlacementId, out placement))
                {
                    continue;
                }

                var inInterior = player.Character.Area == AreaKind.Town && TownGrid.FindInteriorByMapId(mapId) != null;
                if (string.Equals(placement.MapId, mapId, StringComparison.OrdinalIgnoreCase) &&
                    (inInterior || (placement.X == player.Character.X && placement.Y == player.Character.Y)))
                {
                    list.Add(spawn);
                }
            }

            return list;
        }

        private RoomOverride? FindRoomOverride(PlayerState player)
        {
            var mapId = CurrentMapId(player);
            var isTownSubMap = player.Character.Area == AreaKind.Town &&
                (string.Equals(mapId, MapIds.Town, StringComparison.OrdinalIgnoreCase) ||
                 mapId.StartsWith("town:", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(mapId, MapIds.Arena, StringComparison.OrdinalIgnoreCase));
            foreach (var room in _state.Content.Rooms)
            {
                if (!string.IsNullOrWhiteSpace(room.Room) && isTownSubMap &&
                    string.Equals(room.MapId, MapIds.Town, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(room.Room, TownRoomKey(player.Character.TownRoom), StringComparison.OrdinalIgnoreCase) &&
                    TownRoomOverrideApplies(player, room.Room!))
                {
                    return room;
                }

                if (!string.Equals(room.MapId, mapId, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (room.X == player.Character.X && room.Y == player.Character.Y)
                {
                    return room;
                }
            }

            return null;
        }

        /// <summary>Room-graph overrides apply only on the matching landmark tile or inside that building.</summary>
        private bool TownRoomOverrideApplies(PlayerState player, string roomKey)
        {
            var c = player.Character;
            var interior = TownGrid.FindInteriorByMapId(CurrentMapId(player));
            if (interior != null)
            {
                var key = TownRoomKey(TownGridData.ParseTownRoom(interior.TownRoom));
                if (TownGridData.ParseTownRoom(interior.TownRoom) == TownRoom.Square)
                    return false;
                return string.Equals(key, roomKey, StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(interior.Id, roomKey, StringComparison.OrdinalIgnoreCase);
            }

            var map = _state.Town;
            if (!map.InBounds(c.X, c.Y)) return false;
            var tile = map[c.X, c.Y];
            if (string.IsNullOrWhiteSpace(tile.LandmarkId)) return false;
            if (string.Equals(tile.LandmarkId, roomKey, StringComparison.OrdinalIgnoreCase)) return true;
            return roomKey.Equals("gate", StringComparison.OrdinalIgnoreCase) &&
                   tile.LandmarkId.Equals("gate", StringComparison.OrdinalIgnoreCase);
        }

        private static string TownRoomKey(TownRoom room)
        {
            switch (room)
            {
                case TownRoom.Tavern: return "tavern";
                case TownRoom.DungeonGate: return "gate";
                case TownRoom.Arena: return "arena";
                case TownRoom.Hall: return "hall";
                case TownRoom.Tower: return "tower";
                case TownRoom.Alley: return "alley";
                case TownRoom.Temple: return "temple";
                case TownRoom.Lodge: return "lodge";
                case TownRoom.Stage: return "stage";
                default: return "square";
            }
        }

        private string TownNameLive(PlayerState player, TownRoom room)
        {
            var over = FindRoomOverride(player);
            if (over != null && player.Character.TownRoom == room)
            {
                if (Loc.IsChinese(Lang(player)) && !string.IsNullOrWhiteSpace(over.ZhName)) return over.ZhName!;
                if (!string.IsNullOrWhiteSpace(over.Name) && (over.Custom || !Loc.IsChinese(Lang(player)))) return over.Name!;
            }

            return TownName(player, room);
        }

        private string TownDescriptionLive(PlayerState player, TownRoom room)
        {
            var over = FindRoomOverride(player);
            if (over != null)
            {
                if (Loc.IsChinese(Lang(player)) && !string.IsNullOrWhiteSpace(over.ZhDescription)) return over.ZhDescription!;
                if (!string.IsNullOrWhiteSpace(over.Description) && (over.Custom || !Loc.IsChinese(Lang(player)))) return over.Description!;
            }

            return TownDescription(player, room);
        }

        // Town movement is fixed. Describe the same exits used by the compass.
        // Older content and persisted room overrides contain stale exit descriptions.
        private string TownExitsLive(PlayerState player, TownRoom room)
        {
            var zh = Loc.IsChinese(Lang(player));
            var list = new List<string>();
            foreach (var pair in TownMoves(room))
            {
                string direction;
                switch (pair.Key)
                {
                    case "n": direction = zh ? "北" : "north"; break;
                    case "e": direction = zh ? "東" : "east"; break;
                    case "s": direction = zh ? "南" : "south"; break;
                    case "w": direction = zh ? "西" : "west"; break;
                    default: direction = pair.Key; break;
                }

                var destination = TownName(player, pair.Value);
                foreach (var over in _state.Content.Rooms)
                {
                    var matches = pair.Value == TownRoom.Arena
                        ? string.Equals(over.MapId, "town", StringComparison.OrdinalIgnoreCase) &&
                          string.Equals(over.Room, "arena", StringComparison.OrdinalIgnoreCase)
                        : string.Equals(over.MapId, "town", StringComparison.OrdinalIgnoreCase) &&
                          string.Equals(over.Room, TownRoomKey(pair.Value), StringComparison.OrdinalIgnoreCase);
                    if (!matches) continue;
                    if (zh && !string.IsNullOrWhiteSpace(over.ZhName)) destination = over.ZhName!;
                    else if (!string.IsNullOrWhiteSpace(over.Name) && (over.Custom || !zh)) destination = over.Name!;
                    break;
                }

                list.Add(zh ? direction + "（" + destination + "）" : direction + " (" + destination + ")");
            }

            foreach (var vertical in TownVerticalExits(room))
            {
                if (vertical == "d") list.Add(zh ? "下（地下城）" : "down (dungeon)");
                else if (vertical == "u") list.Add(zh ? "上（出口）" : "up (exit)");
            }

            return string.Join(zh ? "、" : ", ", list);
        }
    }
}
