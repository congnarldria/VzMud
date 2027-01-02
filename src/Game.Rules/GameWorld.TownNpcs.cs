using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Game.Core
{
    public sealed partial class GameWorld
    {
        private bool IsProvokableNpc(MonsterSpawn npc)
        {
            if (npc == null || !string.Equals(npc.Kind, "npc", StringComparison.OrdinalIgnoreCase)) return false;
            var template = Content.FindTemplate(npc.TemplateId);
            return template != null && template.Provokable;
        }

        private MonsterSpawn? MatchProvokableNpc(PlayerState player, string argument)
        {
            if (string.IsNullOrWhiteSpace(argument)) return null;
            var npcs = NpcsHere(player).Where(IsProvokableNpc).ToList();
            if (npcs.Count == 0) return null;
            var pin = TargetResolver.FindPin(argument);
            if (pin != null) return npcs.FirstOrDefault(n => pin.Matches(n));
            var exact = npcs.FirstOrDefault(n =>
                string.Equals(n.TemplateId, argument.Trim(), StringComparison.OrdinalIgnoreCase) ||
                n.Aliases.Any(a => string.Equals(a, argument.Trim(), StringComparison.OrdinalIgnoreCase)));
            if (exact != null) return exact;
            var match = TargetResolver.Resolve(npcs, TargetResolver.MonsterIds, argument, Lang(player));
            return match.Success ? match.Value : null;
        }

        private bool TryStartNpcBattle(CommandResult result, PlayerState player, string argument)
        {
            if (string.IsNullOrWhiteSpace(argument)) return false;
            var c = player.Character;
            var npc = MatchProvokableNpc(player, argument);
            if (npc == null) return false;

            // An exact monster name keeps its usual meaning if both kinds of entities are present.
            List<MonsterSpawn> monsters = c.Area == AreaKind.Dungeon
                ? Map[c.X, c.Y].Monsters
                : TownMonsters(c.TownRoom);
            if (TargetResolver.FindPin(argument) == null &&
                monsters.Any(m => string.Equals(m.TemplateId, argument.Trim(), StringComparison.OrdinalIgnoreCase) ||
                                  string.Equals(m.Name, argument.Trim(), StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }

            var active = _state.Battles.Values.FirstOrDefault(b =>
                b.Phase != BattlePhase.Ended && !b.IsArena &&
                (c.Area == AreaKind.Town
                    ? b.TownLocation == c.TownRoom
                    : !b.TownLocation.HasValue && b.TileX == c.X && b.TileY == c.Y));
            if (active != null)
            {
                if (active.ProvokedNpcPlacementId == npc.PlacementId)
                {
                    JoinBattle(active, player);
                    result.Add(player.Name, Loc.T(Lang(player), "ok.encounter"));
                    return true;
                }

                result.Add(player.Name, Loc.T(Lang(player), "error.someoneFighting"));
                result.Ok = false;
                return true;
            }

            var arena = new DungeonTile
            {
                X = c.X,
                Y = c.Y,
                Depth = c.Area == AreaKind.Dungeon ? Map[c.X, c.Y].Depth : 1
            };
            arena.Monsters.Add(npc);
            var members = new List<PlayerState> { player };
            members.AddRange(PartyMembers(player).Where(p => p.Online && p != player && SamePlace(p, player)));
            StartMonsterBattle(result, members, arena, npc);
            if (player.BattleId != null && _state.Battles.TryGetValue(player.BattleId, out var battle))
            {
                var foe = battle.Units.FirstOrDefault(u => u.IsMonster);
                if (foe != null)
                {
                    foreach (var fighter in members)
                    {
                        var unit = battle.FindUnit(fighter.Name);
                        if (unit != null && fighter.BattleId == battle.Id) unit.TargetId = foe.Id;
                    }
                }
            }

            var name = Loc.IsChinese(Lang(player)) && !string.IsNullOrWhiteSpace(npc.ZhName) ? npc.ZhName : npc.Name;
            result.Add(player.Name, ColorMarkup.Wrap("error", Loc.F(Lang(player), "npc.provoked", name)));
            return true;
        }

        private List<MonsterSpawn> FinishNpcVictory(BattleState battle)
        {
            var id = battle.ProvokedNpcPlacementId;
            var npc = _state.LiveNpcs.FirstOrDefault(n =>
                string.Equals(n.PlacementId, id, StringComparison.OrdinalIgnoreCase));
            if (npc == null) return new List<MonsterSpawn>();

            _state.LiveNpcs.Remove(npc);
            for (var y = 0; y < Map.Height; y++)
            {
                for (var x = 0; x < Map.Width; x++)
                {
                    Map[x, y].Npcs.Remove(npc);
                }
            }

            ScheduleRespawnUnlocked(npc, Content.FindTemplate(npc.TemplateId), _state.Clock.NowMs);
            return new List<MonsterSpawn> { npc };
        }

        private bool TryTalkAmbient(CommandResult result, PlayerState player, string argument)
        {
            var npcs = NpcsHere(player).Where(n =>
            {
                var t = Content.FindTemplate(n.TemplateId);
                return t != null && t.Talk != null && t.Talk.Count > 0;
            }).ToList();
            if (npcs.Count == 0) return false;

            MonsterSpawn? npc = null;
            if (string.IsNullOrWhiteSpace(argument))
            {
                // A bare talk still addresses a trainer when one is here.
                if (FindTrainer(player, "trainer") != null) return false;
                npc = npcs[0];
            }
            else
            {
                var match = TargetResolver.Resolve(npcs, TargetResolver.MonsterIds, argument, Lang(player));
                if (match.Success) npc = match.Value;
            }

            if (npc == null) return false;
            var lines = Content.FindTemplate(npc.TemplateId)!.Talk;
            var line = lines[_state.Rng.Next(lines.Count)];
            var lang = Lang(player);
            var zh = Loc.IsChinese(lang);
            var name = zh && !string.IsNullOrWhiteSpace(npc.ZhName) ? npc.ZhName : npc.Name;
            result.Add(player.Name, ColorMarkup.Wrap("npc", Loc.F(lang, "npc.says", name, zh ? line.Zh : line.En)));
            return true;
        }

        private string DescribeLookCreature(PlayerState player, MonsterSpawn spawn)
        {
            var lang = Lang(player);
            var template = Content.FindTemplate(spawn.TemplateId);
            var zh = Loc.IsChinese(lang);
            var description = template == null ? "" : (zh ? template.ZhDescription : template.Description);
            if (string.IsNullOrWhiteSpace(description) && string.Equals(spawn.Kind, "npc", StringComparison.OrdinalIgnoreCase))
            {
                description = Loc.T(lang, "npc.look.default");
            }

            var en = EffectText.EnglishCreatureName(spawn);
            var zhName = EffectText.ChineseCreatureName(spawn);
            var label = zh ? zhName : en;
            label = EntityLabel.Format(EntityLabel.BaseName(label, EntityLabel.CreatureId(spawn), en, spawn.Name), EntityLabel.CreatureId(spawn), 1, 1);
            string text;
            if (string.Equals(spawn.Kind, "npc", StringComparison.OrdinalIgnoreCase))
            {
                text = label + Environment.NewLine + description;
            }
            else
            {
                text = DescribeCreature(spawn, lang);
                if (!string.IsNullOrWhiteSpace(description)) text = description + Environment.NewLine + text;
            }

            var extra = EffectText.DescribeCreature(spawn, lang, _state.Clock.NowMs);
            if (string.Equals(spawn.Kind, "npc", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(extra))
            {
                text += Environment.NewLine + extra;
            }
            if (string.Equals(spawn.Kind, "npc", StringComparison.OrdinalIgnoreCase))
                text += Environment.NewLine + DescribeNpcFeeding(player, spawn);

            return text;
        }

        internal List<MonsterSpawn> AreaNpcsAt(string mapId, int x, int y)
        {
            var result = new List<MonsterSpawn>();
            foreach (var spawn in _state.LiveNpcs)
            {
                if (!_state.LivePlacement.TryGetValue(spawn.PlacementId, out var placement)) continue;
                if (string.Equals(placement.MapId, mapId, StringComparison.OrdinalIgnoreCase) &&
                    placement.X == x && placement.Y == y &&
                    string.Equals(spawn.Kind, "npc", StringComparison.OrdinalIgnoreCase))
                {
                    result.Add(spawn);
                }
            }

            return result;
        }

        internal bool TryMapTownRoom(string mapId, int x, int y, out TownRoom room)
        {
            var interior = TownGrid.FindInteriorByMapId(mapId);
            if (interior != null)
            {
                room = TownGridData.ParseTownRoom(interior.TownRoom);
                return x == interior.ExitX && y == interior.ExitY;
            }

            if (string.Equals(mapId, MapIds.Town, StringComparison.OrdinalIgnoreCase) && Town.InBounds(x, y))
            {
                var tile = Town[x, y];
                if (!string.IsNullOrWhiteSpace(tile.LandmarkId) &&
                    TownGrid.Landmarks.TryGetValue(tile.LandmarkId, out var lm))
                {
                    room = TownGridData.ParseTownRoom(lm.TownRoom);
                    return true;
                }
            }

            room = TownRoom.Square;
            return false;
        }

        internal List<MonsterSpawn> AreaMonstersAt(string mapId, int x, int y) =>
            TryMapTownRoom(mapId, x, y, out var room) ? TownMonsters(room) : new List<MonsterSpawn>();

        internal List<Chest> AreaChestsAt(string mapId, int x, int y) =>
            TryMapTownRoom(mapId, x, y, out var room) && _townRiftRooms.TryGetValue(room, out var state)
                ? state.Tile.Chests
                : new List<Chest>();

        private void AppendTownMapEntities(MinimapSnapshot snap, PlayerState player)
        {
            var c = player.Character;
            var mapId = CurrentMapId(player);
            foreach (var m in AreaMonstersAt(mapId, c.X, c.Y))
            {
                snap.Entities.Add(new EntitySnapshot
                {
                    Name = m.Name, Id = EntityLabel.CreatureId(m), EntityType = "monster", X = c.X, Y = c.Y
                });
            }

            foreach (var chest in ChestsHere(player))
            {
                snap.Entities.Add(new EntitySnapshot
                {
                    Name = EntityLabel.ChestName(chest, Lang(player)), Id = EntityLabel.ChestId(chest),
                    EntityType = "chest", X = c.X, Y = c.Y
                });
            }

            if (TryGround(player, out var ground, out _))
            {
                foreach (var item in ground)
                {
                    snap.Entities.Add(new EntitySnapshot
                    {
                        Name = item.Name, Id = EntityLabel.ItemId(item), EntityType = "item", X = c.X, Y = c.Y
                    });
                }
            }
        }

        private void AppendTownChests(StringBuilder sb, PlayerState player)
        {
            var chests = ChestsHere(player);
            if (chests.Count > 0)
            {
                sb.AppendLine(Loc.F(Lang(player), "look.chests", EntityLabel.JoinChests(chests, Lang(player))));
            }
        }

        internal string MapEntitiesLine(PlayerState player, int x, int y, string lang, IEnumerable<PlayerState>? occupants = null)
        {
            var parts = new List<string>();
            var mapId = CurrentMapId(player);
            var dungeon = player.Character.Area == AreaKind.Dungeon;
            List<MonsterSpawn> monsters, npcs;
            List<Chest> chests;
            var reveal = IsMapRevealEnabled(mapId);
            var current = player.Character.X == x && player.Character.Y == y;
            var canChest = true;
            var canPlayers = true;
            if (dungeon)
            {
                var tile = Map[x, y];
                var foggy = tile.TileEffects.Any(e => e != null && e.ExpiresAtMs > _state.Clock.NowMs &&
                                                     string.Equals(e.SkillId, "fog", StringComparison.OrdinalIgnoreCase));
                monsters = !foggy && (current || reveal || CanSenseDynamicOnTile(player, x, y, "monster", out _))
                    ? tile.Monsters.Where(m => !string.Equals(m.Kind, "npc", StringComparison.OrdinalIgnoreCase)).ToList()
                    : new List<MonsterSpawn>();
                npcs = !foggy && (current || reveal) ? tile.Npcs.ToList() : new List<MonsterSpawn>();
                canChest = current || reveal || CanSenseDynamicOnTile(player, x, y, "chest", out _);
                chests = canChest && tile.Chests != null ? tile.Chests : new List<Chest>();
                canPlayers = current || reveal || CanSenseDynamicOnTile(player, x, y, "player", out _);
                if (foggy && !current)
                {
                    canPlayers = false;
                    chests = new List<Chest>();
                }
            }
            else
            {
                monsters = AreaMonstersAt(mapId, x, y);
                npcs = AreaNpcsAt(mapId, x, y);
                chests = AreaChestsAt(mapId, x, y);
            }

            if (npcs.Count > 0)
                parts.Add(ColorMarkup.Wrap("map.npc", "N " + ColorMarkup.Strip(EntityLabel.JoinCreatures(npcs, lang))));
            if (monsters.Count > 0)
                parts.Add(ColorMarkup.Wrap("map.monster", "! " + ColorMarkup.Strip(EntityLabel.JoinCreatures(monsters, lang))));
            if (chests.Count > 0)
                parts.Add(ColorMarkup.Wrap("map.chest", "C " + ColorMarkup.Strip(EntityLabel.JoinChests(chests, lang))));

            var people = (occupants ?? _state.Players.Values).Where(p =>
                p.Online && !ReferenceEquals(p, player) &&
                string.Equals(CurrentMapId(p), mapId, StringComparison.OrdinalIgnoreCase) &&
                p.Character.X == x && p.Character.Y == y &&
                (canPlayers || (!string.IsNullOrEmpty(player.PartyId) && player.PartyId == p.PartyId)))
                .Select(p => p.Name).ToList();
            if (people.Count > 0)
                parts.Add(ColorMarkup.Wrap("map.player", "@ " + string.Join(", ", people)));

            if (parts.Count == 0) return "";
            var place = "(" + x + "," + y + ")";
            if (!dungeon && TryMapTownRoom(mapId, x, y, out var room))
            {
                var name = Loc.IsChinese(lang) == Loc.IsChinese(Lang(player)) ? TownNameLive(player, room) : room.ToString();
                place += " " + ColorMarkup.Strip(name);
            }

            return place + ": " + string.Join("  ", parts);
        }
    }
}
