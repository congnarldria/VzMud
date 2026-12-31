using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Core
{
    public sealed partial class GameWorld
    {
        private ContentPack _content = ContentPack.CreateBuiltIn();
        private readonly List<MonsterSpawn> _liveNpcs = new List<MonsterSpawn>();
        private readonly Dictionary<string, NpcPlacement> _livePlacement =
            new Dictionary<string, NpcPlacement>(StringComparer.OrdinalIgnoreCase);

        public HashSet<string> Admins { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> BotPlayers { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public IContentStore? ContentStore { get; set; }
        public IAssistantBridge? Bridge { get; set; }
        public Action<string>? AdminNotice { get; set; }

        public ContentPack Content
        {
            get { return _content; }
        }

        public string? ApplyContent(ContentPack pack)
        {
            lock (_sync)
            {
                return ApplyContentUnlocked(pack);
            }
        }

        public string? ReloadContent()
        {
            lock (_sync)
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
            var error = pack.Validate();
            if (error != null)
            {
                return error;
            }

            _content = pack;
            Loc.SetOverrides(pack.Help);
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

            _liveNpcs.Clear();
            _livePlacement.Clear();
            foreach (var placement in _content.Placements)
            {
                var depth = 1;
                if (string.Equals(placement.MapId, MapIds.Dungeon(1), StringComparison.OrdinalIgnoreCase) &&
                    Map.InBounds(placement.X, placement.Y))
                {
                    depth = Map[placement.X, placement.Y].Depth;
                }

                var spawn = _content.Spawn(placement, depth);
                _liveNpcs.Add(spawn);
                _livePlacement[placement.Id] = placement;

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

        private void HandleReload(CommandResult result, PlayerState player)
        {
            if (!RequireAdmin(result, player))
            {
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
            foreach (var room in _content.Rooms)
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

                _content.Rooms.Add(found);
            }

            found.Description = text.Trim();
            found.Custom = true;
            PersistRooms(result, player);
            result.Add(player.Name, Loc.T(Lang(player), "ok.desc"));
        }

        private void HandleAsk(CommandResult result, PlayerState player, string text)
        {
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

            var now = _clock.NowMs;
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

            if (_content.FindTemplate(templateId) == null)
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
            _content.Placements.Add(placement);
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

            var match = _content.Placements.FirstOrDefault(p =>
                string.Equals(p.Id, id.Trim(), StringComparison.OrdinalIgnoreCase) ||
                p.Id.StartsWith(id.Trim(), StringComparison.OrdinalIgnoreCase));
            if (match == null)
            {
                result.Add(player.Name, Loc.F(Lang(player), "error.npcMissing", id.Trim()));
                result.Ok = false;
                return;
            }

            _content.Placements.Remove(match);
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
                ContentStore.SavePlacements(_content.Placements);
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
                ContentStore.SaveRooms(_content.Rooms);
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
            foreach (var spawn in _liveNpcs)
            {
                NpcPlacement placement;
                if (!_livePlacement.TryGetValue(spawn.PlacementId, out placement))
                {
                    continue;
                }

                if (string.Equals(placement.MapId, mapId, StringComparison.OrdinalIgnoreCase) &&
                    placement.X == player.Character.X && placement.Y == player.Character.Y)
                {
                    list.Add(spawn);
                }
            }

            return list;
        }

        private RoomOverride? FindRoomOverride(PlayerState player)
        {
            var mapId = CurrentMapId(player);
            foreach (var room in _content.Rooms)
            {
                if (!string.Equals(room.MapId, mapId, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(room.Room) &&
                    player.Character.Area == AreaKind.Town &&
                    string.Equals(room.Room, TownRoomKey(player.Character.TownRoom), StringComparison.OrdinalIgnoreCase))
                {
                    return room;
                }

                if (room.X == player.Character.X && room.Y == player.Character.Y)
                {
                    return room;
                }
            }

            return null;
        }

        private static string TownRoomKey(TownRoom room)
        {
            switch (room)
            {
                case TownRoom.Tavern: return "tavern";
                case TownRoom.DungeonGate: return "gate";
                case TownRoom.Arena: return "arena";
                default: return "square";
            }
        }

        private string TownNameLive(PlayerState player, TownRoom room)
        {
            var over = FindRoomOverride(player);
            if (over != null && !string.IsNullOrWhiteSpace(over.Name) && player.Character.TownRoom == room &&
                (over.Custom || !Loc.IsChinese(Lang(player))))
            {
                return over.Name!;
            }

            return TownName(player, room);
        }

        private string TownDescriptionLive(PlayerState player, TownRoom room)
        {
            var over = FindRoomOverride(player);
            if (over != null && !string.IsNullOrWhiteSpace(over.Description) &&
                (over.Custom || !Loc.IsChinese(Lang(player))))
            {
                return over.Description!;
            }

            return TownDescription(player, room);
        }

        private string TownExitsLive(PlayerState player, TownRoom room)
        {
            var over = FindRoomOverride(player);
            if (over != null && !string.IsNullOrWhiteSpace(over.Exits) &&
                (over.Custom || !Loc.IsChinese(Lang(player))))
            {
                return over.Exits!;
            }

            return TownExits(player, room);
        }
    }
}
