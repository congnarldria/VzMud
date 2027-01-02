using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Core
{
    public sealed partial class GameWorld
    {
        /// <summary>How many tiles ahead the first-person grid view reaches.</summary>
        public const int FirstPersonDepth = 4;

        private const int FirstPersonHalfWidth = 2;

        private bool FirstPersonWalkable(PlayerState player, int x, int y)
        {
            if (player.Character.Area == AreaKind.Dungeon)
            {
                return Map.Walkable(x, y) && !IsTileBlockedByWall(x, y);
            }

            var am = CurrentAreaMap(player);
            return am.InBounds(x, y) && am.Walkable(x, y);
        }

        private bool FirstPersonInBounds(PlayerState player, int x, int y)
        {
            if (player.Character.Area == AreaKind.Dungeon) return Map.InBounds(x, y);
            return CurrentAreaMap(player).InBounds(x, y);
        }

        private SecretPassageDef? FindSecretPassageEitherSide(PlayerState player, int x, int y, Direction dir)
        {
            var mapId = CurrentMapId(player);
            var sp = FindSecretPassage(mapId, x, y, dir);
            if (sp != null) return sp;
            Directions.Offset(dir, out var dx, out var dy);
            var list = Content.World?.SecretPassages;
            if (list == null) return null;
            var back = Directions.Opposite(dir);
            foreach (var other in list)
            {
                if (other == null || other.OneWay) continue;
                if (!string.Equals(other.MapId, mapId, StringComparison.OrdinalIgnoreCase)) continue;
                if (other.DestX == x && other.DestY == y && other.X == x + dx && other.Y == y + dy &&
                    Directions.TryParse(other.Side, out var od) && od == back)
                {
                    return other;
                }
            }
            return null;
        }

        /// <summary>
        /// Edge code as the viewer perceives it: open, wall, door-open, door-closed, door-locked or secret.
        /// Undiscovered secret passages and secret edges are plain walls.
        /// </summary>
        private string FirstPersonEdgeCode(PlayerState player, int x, int y, Direction dir)
        {
            if (!FirstPersonInBounds(player, x, y))
            {
                return "wall";
            }

            var edge = GetCurrentEdge(player, x, y, dir);
            var code = edge.SnapshotCode(IsSecretEdgeDiscovered(player, edge), _state.Clock.NowMs);
            Directions.Offset(dir, out var dx, out var dy);
            var beyondWalkable = FirstPersonWalkable(player, x + dx, y + dy);

            var sp = FindSecretPassageEitherSide(player, x, y, dir);
            if (sp != null)
            {
                if (!HasDiscoveredSecret(player, sp.Id)) return "wall";
                // A discovered passage to an adjacent tile is an opening; otherwise it is a passage in the wall face.
                if (sp.DestX == x + dx && sp.DestY == y + dy && beyondWalkable) return "open";
                if (sp.X == x + dx && sp.Y == y + dy && beyondWalkable) return "open";
                return "secret";
            }

            if (code == "open" && !beyondWalkable)
            {
                return "wall";
            }

            // Building doors stay visible even though the outdoor building tile is not walkable.
            if (code == "door-open")
            {
                return code;
            }

            if (code.StartsWith("door-", StringComparison.Ordinal) && !beyondWalkable && code != "door-open")
            {
                return code;
            }

            return code;
        }

        private static bool FirstPersonSightPasses(string code)
        {
            return code == "open" || code == "door-open";
        }

        /// <summary>Computes the visible cells of the first-person grid view for a player.</summary>
        public FirstPersonView BuildFirstPersonView(string name)
        {
            lock (_state.Sync)
            {
                var p = Find(name);
                if (p == null) return new FirstPersonView();
                return BuildFirstPersonView(p, null);
            }
        }

        private FirstPersonView BuildFirstPersonView(PlayerState player, List<WebEntity>? context)
        {
            SyncMapPosition(player);
            var c = player.Character;
            var lang = Lang(player);
            var view = new FirstPersonView
            {
                Area = CurrentAreaName(player),
                Facing = Directions.ToGlyph(c.Facing).ToLowerInvariant(),
                FacingName = Loc.DirectionName(lang, c.Facing),
                Depth = FirstPersonDepth,
                Bump = player.BumpSerial
            };

            // Both dungeon and town (outdoor + building interiors) use the grid perspective view.

            view.Mode = "grid";
            view.X = c.X;
            view.Y = c.Y;
            view.MapId = CurrentMapId(player);
            var facing = c.Facing;
            var left = Directions.TurnLeft(facing);
            var right = Directions.TurnRight(facing);
            Directions.Offset(facing, out var fx, out var fy);
            Directions.Offset(right, out var rx, out var ry);

            // Relative (depth, lateral) -> visible
            var visible = new HashSet<long>();
            long Key(int d, int l) => ((long)(d + 16) << 8) | (long)(l + 16);
            void World(int d, int l, out int x, out int y)
            {
                x = c.X + fx * d + rx * l;
                y = c.Y + fy * d + ry * l;
            }

            var queue = new Queue<Tuple<int, int>>();
            visible.Add(Key(0, 0));
            queue.Enqueue(Tuple.Create(0, 0));
            while (queue.Count > 0)
            {
                var cur = queue.Dequeue();
                var d = cur.Item1;
                var l = cur.Item2;
                World(d, l, out var x, out var y);

                void TryAdd(int nd, int nl)
                {
                    if (nd < 0 || nd > FirstPersonDepth || Math.Abs(nl) > FirstPersonHalfWidth) return;
                    World(nd, nl, out var nx, out var ny);
                    if (!FirstPersonWalkable(player, nx, ny)) return;
                    if (visible.Add(Key(nd, nl))) queue.Enqueue(Tuple.Create(nd, nl));
                }

                if (FirstPersonSightPasses(FirstPersonEdgeCode(player, x, y, facing))) TryAdd(d + 1, l);
                // Sideways sight only spreads outward, which keeps the view a forward cone.
                if (l <= 0 && FirstPersonSightPasses(FirstPersonEdgeCode(player, x, y, left))) TryAdd(d, l - 1);
                if (l >= 0 && FirstPersonSightPasses(FirstPersonEdgeCode(player, x, y, right))) TryAdd(d, l + 1);
            }

            foreach (var key in visible.OrderBy(k => k))
            {
                var d = (int)(key >> 8) - 16;
                var l = (int)(key & 0xff) - 16;
                World(d, l, out var x, out var y);
                var cell = new FirstPersonCell
                {
                    Depth = d,
                    Lateral = l,
                    Front = FirstPersonEdgeCode(player, x, y, facing),
                    Left = FirstPersonEdgeCode(player, x, y, left),
                    Right = FirstPersonEdgeCode(player, x, y, right),
                    Back = FirstPersonEdgeCode(player, x, y, Directions.Opposite(facing)),
                    Floor = FirstPersonFloor(player, x, y)
                };
                FillFirstPersonCellPlace(player, cell, x, y, facing, left, right);
                AddFirstPersonMarkers(player, cell.Markers, x, y, d == 0 && l == 0, context);
                view.Cells.Add(cell);
            }

            view.Cells.Sort((a, b) => a.Depth != b.Depth ? a.Depth.CompareTo(b.Depth) : a.Lateral.CompareTo(b.Lateral));
            FillScene(player, view);
            FillFirstPersonOrientation(player, view);
            FillFirstPersonProps(player, view);
            return view;
        }

        private void FillFirstPersonProps(PlayerState player, FirstPersonView view)
        {
            if (player.Character.Area != AreaKind.Town) return;
            if (TownGrid.FindInteriorByMapId(CurrentMapId(player)) != null) return;
            var c = player.Character;
            foreach (var prop in OutdoorTownProps())
            {
                var dx = prop.X - c.X;
                var dy = prop.Y - c.Y;
                if (Math.Abs(dx) + Math.Abs(dy) > 8) continue;
                view.Props.Add(new FirstPersonProp
                {
                    Type = prop.Type,
                    Dx = dx,
                    Dy = dy,
                    Color = prop.Color,
                    Near = prop.Near
                });
            }
        }

        private readonly struct OutdoorProp
        {
            public OutdoorProp(int x, int y, string type, string color = "", string near = "")
            {
                X = x; Y = y; Type = type; Color = color; Near = near;
            }
            public int X { get; }
            public int Y { get; }
            public string Type { get; }
            public string Color { get; }
            public string Near { get; }
        }

        private static List<OutdoorProp> OutdoorTownProps()
        {
            return new List<OutdoorProp>
            {
                new OutdoorProp(10, 11, "fountain", near: "fountain"),
                new OutdoorProp(10, 11, "pigeons", near: "pigeons"),
                new OutdoorProp(9, 11, "stall", "#c8453a", "merchant"),
                new OutdoorProp(9, 12, "crates", "#e08a2e"),
                new OutdoorProp(9, 11, "fruit"),
                new OutdoorProp(11, 11, "noticeboard"),
                new OutdoorProp(11, 11, "adventurers", near: "adventurer"),
                new OutdoorProp(23, 11, "pillar"),
                new OutdoorProp(23, 11, "brazier"),
                new OutdoorProp(22, 11, "stairwell"),
                new OutdoorProp(3, 19, "barrel"),
                new OutdoorProp(3, 19, "laundry"),
                new OutdoorProp(8, 9, "lanterns"),
                new OutdoorProp(14, 5, "lanterns"),
                new OutdoorProp(5, 9, "lanterns"),
                new OutdoorProp(16, 9, "forgeglow"),
                new OutdoorProp(11, 17, "pennants")
            };
        }

        private void FillFirstPersonCellPlace(PlayerState player, FirstPersonCell cell, int x, int y, Direction facing, Direction left, Direction right)
        {
            if (player.Character.Area == AreaKind.Dungeon)
            {
                cell.Facade = "dungeon";
                return;
            }

            var map = CurrentAreaMap(player);
            if (!map.InBounds(x, y)) return;
            var tile = map[x, y];
            cell.District = tile.District ?? "";
            cell.BuildingId = tile.BuildingId ?? "";
            cell.ObjectProp = tile.ObjectPropType ?? "";
            cell.ObjectName = tile.ObjectName ?? "";
            cell.Facade = FacadeForBuilding(tile.BuildingId, tile.District, tile.TileType);
            cell.FrontBuilding = NeighborBuildingId(map, x, y, facing);
            cell.LeftBuilding = NeighborBuildingId(map, x, y, left);
            cell.RightBuilding = NeighborBuildingId(map, x, y, right);
            cell.BackBuilding = NeighborBuildingId(map, x, y, Directions.Opposite(facing));
            FindFacade(map, x, y, left, out var leftFacade, out var leftSteps);
            FindFacade(map, x, y, right, out var rightFacade, out var rightSteps);
            FindFacade(map, x, y, facing, out var frontFacade, out var frontSteps);
            cell.LeftFacade = leftFacade;
            cell.RightFacade = rightFacade;
            cell.FrontFacade = frontFacade;
            cell.LeftFacadeSteps = leftSteps;
            cell.RightFacadeSteps = rightSteps;
            cell.FrontFacadeSteps = frontSteps;
        }

        private static void FindFacade(AreaMap map, int x, int y, Direction dir, out string facade, out int steps)
        {
            facade = "";
            steps = 0;
            Directions.Offset(dir, out var dx, out var dy);
            var limit = Math.Max(map.Width, map.Height);
            for (var i = 1; i <= limit; i++)
            {
                var nx = x + dx * i;
                var ny = y + dy * i;
                if (!map.InBounds(nx, ny))
                {
                    facade = "citywall";
                    steps = i;
                    return;
                }
                var tile = map[nx, ny];
                if (tile.Kind == AreaTileKind.Building && !string.IsNullOrWhiteSpace(tile.BuildingId))
                {
                    facade = tile.BuildingId;
                    steps = i;
                    return;
                }
                if (!tile.Walkable)
                {
                    facade = "citywall";
                    steps = i;
                    return;
                }
            }

            facade = "citywall";
            steps = limit;
        }

        private static string NeighborBuildingId(AreaMap map, int x, int y, Direction dir)
        {
            Directions.Offset(dir, out var dx, out var dy);
            var nx = x + dx;
            var ny = y + dy;
            if (!map.InBounds(nx, ny)) return "";
            var tile = map[nx, ny];
            if (tile.Kind == AreaTileKind.Building && !string.IsNullOrWhiteSpace(tile.BuildingId))
                return tile.BuildingId;
            return "";
        }

        private static string FacadeForBuilding(string? buildingId, string? district, string? tileType)
        {
            switch ((buildingId ?? "").ToLowerInvariant())
            {
                case "tavern": return "tavern";
                case "smithy": return "smithy";
                case "temple": return "temple";
                case "bakery": return "bakery";
                case "herbalist": return "herbalist";
                case "cottage": return "cottage";
                case "hall": return "hall";
                case "tower": return "tower";
                case "arena": return "arena";
                case "lodge": return "lodge";
                case "stage": return "stage";
            }
            if (string.Equals(tileType, "wall", StringComparison.OrdinalIgnoreCase)) return "citywall";
            return string.IsNullOrWhiteSpace(district) ? "house" : district!;
        }

        private void FillFirstPersonOrientation(PlayerState player, FirstPersonView view)
        {
            var c = player.Character;
            var lang = Lang(player);
            var zh = Loc.IsChinese(lang);
            view.Skyline["n"] = "mountains";
            view.Skyline["e"] = "dungeon-arch";
            view.Skyline["s"] = "arena-walls";
            view.Skyline["w"] = "sun";

            if (c.Area == AreaKind.Dungeon)
            {
                view.District = "dungeon";
                view.DistrictName = zh ? "地城" : "Dungeon";
                view.Skyline["n"] = "dripstone";
                view.Skyline["e"] = "torchglow";
                view.Skyline["s"] = "deepdark";
                view.Skyline["w"] = "mosswall";
                return;
            }

            var map = CurrentAreaMap(player);
            var interior = TownGrid.FindInteriorByMapId(CurrentMapId(player));
            if (interior != null)
            {
                view.District = interior.BuildingId;
                view.DistrictName = zh ? interior.ZhName : interior.Name;
                view.Skyline["n"] = "interior";
                view.Skyline["e"] = "interior";
                view.Skyline["s"] = "interior";
                view.Skyline["w"] = "interior";
                return;
            }

            if (map.InBounds(c.X, c.Y))
            {
                var tile = map[c.X, c.Y];
                view.District = tile.District ?? "";
                if (!string.IsNullOrWhiteSpace(tile.District) && TownGrid.Districts.TryGetValue(tile.District, out var dist))
                    view.DistrictName = zh ? dist.ZhName : dist.Name;
            }

            foreach (var lm in TownGrid.Landmarks.Values)
            {
                int lx, ly;
                string kind;
                if (string.Equals(lm.MapId, MapIds.Town, StringComparison.OrdinalIgnoreCase))
                {
                    lx = lm.X; ly = lm.Y; kind = lm.Id;
                }
                else if (lm.OutsideX.HasValue && lm.OutsideY.HasValue)
                {
                    lx = lm.OutsideX.Value; ly = lm.OutsideY.Value; kind = lm.BuildingId ?? lm.Id;
                }
                else continue;

                var dx = lx - c.X;
                var dy = ly - c.Y;
                var dist = Math.Abs(dx) + Math.Abs(dy);
                if (dist == 0 || dist > 14) continue;
                view.Landmarks.Add(new FirstPersonLandmark
                {
                    Id = lm.Id,
                    Name = zh ? lm.ZhName : lm.Name,
                    Dx = dx,
                    Dy = dy,
                    Dist = dist,
                    Kind = kind
                });
            }
        }

        private string FirstPersonFloor(PlayerState player, int x, int y)
        {
            if (player.Character.Area == AreaKind.Dungeon)
            {
                var t = Map[x, y];
                if (t.Kind == TileKind.Start || t.Kind == TileKind.Exit) return "stairs";
                return "floor";
            }

            var am = CurrentAreaMap(player);
            if (!am.InBounds(x, y)) return "floor";
            var at = am[x, y];
            if (at.Kind == AreaTileKind.Gate || at.Kind == AreaTileKind.Stairs) return "stairs";
            if (at.Kind == AreaTileKind.Square || at.Kind == AreaTileKind.Plaza) return "plaza";
            if (at.Kind == AreaTileKind.Alley) return "alley";
            if (at.Kind == AreaTileKind.Counter) return "counter";
            if (at.Kind == AreaTileKind.Hearth) return "hearth";
            if (at.Kind == AreaTileKind.Altar) return "altar";
            return "floor";
        }

        private void BuildFirstPersonRoom(PlayerState player, FirstPersonView view, List<WebEntity>? context)
        {
            view.Mode = "room";
            var c = player.Character;
            var lang = Lang(player);
            var exits = new HashSet<string>(TownMoves(c.TownRoom).Select(m => m.Key), StringComparer.OrdinalIgnoreCase);
            var facing = c.Facing;
            var relative = new Dictionary<string, Direction>
            {
                ["ahead"] = facing,
                ["left"] = Directions.TurnLeft(facing),
                ["right"] = Directions.TurnRight(facing),
                ["behind"] = Directions.Opposite(facing)
            };
            foreach (var pair in relative)
            {
                var token = Directions.ToGlyph(pair.Value).ToLowerInvariant();
                view.RoomWalls[pair.Key] = exits.Contains(token) ? "open" : "wall";
                view.RoomLabels[pair.Key] = Loc.DirectionName(lang, pair.Value);
            }

            if (c.TownRoom == TownRoom.Square || c.TownRoom == TownRoom.DungeonGate)
            {
                view.Floor = "stairs";
            }

            AddFirstPersonMarkers(player, view.RoomMarkers, c.X, c.Y, true, context);
        }

        private void AddFirstPersonMarkers(PlayerState player, List<FirstPersonMarker> markers, int x, int y, bool here, List<WebEntity>? context)
        {
            var c = player.Character;
            var lang = Lang(player);
            var zh = Loc.IsChinese(lang);
            var mapId = CurrentMapId(player);
            var dungeon = c.Area == AreaKind.Dungeon;
            var nowMs = _state.Clock.NowMs;

            void AddContext(string reference, string type, string label, string state)
            {
                if (context == null || string.IsNullOrEmpty(reference)) return;
                if (context.Any(e => e.Ref == reference)) return;
                context.Add(new WebEntity { Ref = reference, Type = type, Name = label, State = state });
            }

            string CreatureLabel(MonsterSpawn m)
            {
                var id = EntityLabel.CreatureId(m);
                var display = zh ? EffectText.ChineseCreatureName(m) : EffectText.EnglishCreatureName(m);
                display = EntityLabel.BaseName(CleanWeb(display), id);
                return display + "(" + id + ")";
            }

            // Same visibility rules as the map. The player's own tile always shows its entities.
            var permissions = new MapEntityPermissions
            {
                Monsters = true, Npcs = true, Players = true, Party = true, Chests = true, Loot = true
            };
            MinimapTile? mapTile = null;
            if (dungeon && !here)
            {
                mapTile = BuildMapTileForPlayer(player, x, y, permissions);
                if (!mapTile.Explored)
                {
                    permissions.Monsters = false;
                    permissions.Npcs = false;
                    permissions.Players = false;
                    permissions.Party = false;
                    permissions.Chests = false;
                    permissions.Loot = false;
                }
            }

            var ownFog = dungeon && here && Map[x, y].TileEffects.Any(e => e != null && e.ExpiresAtMs > nowMs && string.Equals(e.SkillId, "fog", StringComparison.OrdinalIgnoreCase));
            if (ownFog)
            {
                permissions.Monsters = false;
                permissions.Npcs = false;
                permissions.Chests = false;
                permissions.Loot = false;
            }

            var monsters = new List<MonsterSpawn>();
            var npcs = new List<MonsterSpawn>();
            if (dungeon)
            {
                var t = Map[x, y];
                if (permissions.Monsters)
                    monsters.AddRange(t.Monsters.Where(m => !string.Equals(m.Kind, "npc", StringComparison.OrdinalIgnoreCase)));
                if (permissions.Npcs)
                {
                    npcs.AddRange(t.Npcs);
                    if (here)
                        monsters.AddRange(t.Monsters.Where(m => string.Equals(m.Kind, "npc", StringComparison.OrdinalIgnoreCase)));
                }
            }
            else
            {
                if (here) monsters.AddRange(TownMonsters(c.TownRoom));
                npcs.AddRange(AreaNpcsAt(mapId, x, y));
            }

            foreach (var m in monsters)
            {
                var label = CreatureLabel(m);
                var reference = WebRef(m);
                markers.Add(new FirstPersonMarker { Ref = reference, Type = "monster", Label = label });
                AddContext(reference, "monster", label, zh ? "生物" : "Creature");
            }

            foreach (var m in npcs)
            {
                var label = CreatureLabel(m);
                var reference = WebRef(m);
                markers.Add(new FirstPersonMarker { Ref = reference, Type = "npc", Label = label });
                AddContext(reference, "npc", label, "NPC");
            }

            foreach (var o in _state.Players.Values)
            {
                if (!o.Online || ReferenceEquals(o, player) || !SameMap(player, o)) continue;
                if (o.Character.X != x || o.Character.Y != y) continue;
                var party = !string.IsNullOrEmpty(player.PartyId) && player.PartyId == o.PartyId;
                if (!(party ? permissions.Party : permissions.Players)) continue;
                var reference = WebRef(o);
                markers.Add(new FirstPersonMarker { Ref = reference, Type = "player", Label = o.Name });
                AddContext(reference, "player", o.Name, zh ? "玩家" : "Player");
            }

            // Chests, corpses and floor items
            List<Chest> chests;
            List<Corpse> corpses;
            List<Item> items;
            var gold = 0;
            if (dungeon)
            {
                var t = Map[x, y];
                chests = permissions.Chests ? t.Chests.ToList() : new List<Chest>();
                corpses = permissions.Loot ? t.Corpses.ToList() : new List<Corpse>();
                items = permissions.Loot ? t.GroundItems.ToList() : new List<Item>();
                gold = permissions.Loot ? t.GroundGold : 0;
                if (!here)
                {
                    // On distant tiles the map only reports corpses that still hold loot.
                    corpses = corpses.Where(co => co.Items.Count > 0 || co.Gold > 0).ToList();
                }
            }
            else if (here)
            {
                chests = AreaChestsAt(mapId, x, y);
                corpses = new List<Corpse>();
                items = new List<Item>();
            }
            else
            {
                chests = new List<Chest>();
                corpses = new List<Corpse>();
                items = new List<Item>();
            }

            foreach (var chest in chests)
            {
                var id = EntityLabel.ChestId(chest);
                var label = EntityLabel.ChestName(chest, lang) + "(" + id + ")";
                var reference = WebRef(chest);
                markers.Add(new FirstPersonMarker { Ref = reference, Type = "chest", Label = label });
                AddContext(reference, "chest", label, zh ? "寶箱" : "Chest");
            }

            foreach (var corpse in corpses)
            {
                var id = string.IsNullOrWhiteSpace(corpse.TemplateId) ? "corpse" : corpse.TemplateId;
                var corpseId = id == "corpse" ? "corpse" : id + "-corpse";
                var display = zh && !string.IsNullOrWhiteSpace(corpse.TemplateId) ? Loc.MonsterName(lang, corpse.TemplateId) : corpse.Name;
                if (string.IsNullOrWhiteSpace(display)) display = id;
                display = EntityLabel.BaseName(CleanWeb(display), id);
                var label = display + (zh ? "的屍體" : " corpse") + "(" + corpseId + ")";
                var reference = WebRef(corpse);
                markers.Add(new FirstPersonMarker { Ref = reference, Type = "corpse", Label = label });
                AddContext(reference, "corpse", label, zh ? "屍體" : "Corpse");
            }

            foreach (var item in items)
            {
                var id = EntityLabel.ItemId(item);
                var display = zh ? EffectText.ChineseItemName(item) : EffectText.EnglishItemName(item);
                display = EntityLabel.BaseName(CleanWeb(display), id);
                var label = display + "(" + id + ")";
                var reference = WebRef(item);
                markers.Add(new FirstPersonMarker { Ref = reference, Type = "item", Label = label });
                AddContext(reference, "item", label, zh ? "物品・在地上" : "Item · on the ground");
            }

            if (gold > 0)
            {
                markers.Add(new FirstPersonMarker { Type = "gold", Label = gold + (zh ? " 金幣" : " gold") });
            }

            // Tile and edge states (traps) only when this viewer can perceive them.
            var tileStates = mapTile != null ? mapTile.VisibleStates : CollectVisibleStatesForTile(player, x, y);
            foreach (var st in tileStates)
            {
                markers.Add(new FirstPersonMarker { Type = "trap", Label = st.Name, Side = st.Side });
            }

            if (FirstPersonFloor(player, x, y) == "stairs")
            {
                markers.Add(new FirstPersonMarker { Type = "stairs", Label = zh ? "出入口" : "Stairs" });
            }
        }
    }
}
