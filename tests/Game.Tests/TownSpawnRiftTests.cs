using System;
using System.IO;
using System.Linq;
using Game.Core;
using Game.Server;
using Xunit;

namespace Game.Tests
{
    public sealed class TownSpawnRiftTests : IDisposable
    {
        private readonly ClassCatalog _previous = ClassCatalogLive.Current;
        private readonly ManualGameClock _clock = new ManualGameClock();
        private readonly GameWorld _world;
        private readonly Character _admin;
        private readonly Character _guest;
        private readonly Character _other;

        public TownSpawnRiftTests()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "content", "world.json")))
                dir = dir.Parent;
            Assert.NotNull(dir);
            _world = new GameWorld(5151, _clock, 1000);
            Assert.Null(_world.ApplyContent(new ContentFolderStore(Path.Combine(dir!.FullName, "content")).Load()));
            _admin = Character.CreateNew("cc");
            _guest = Character.CreateNew("Guest");
            _other = Character.CreateNew("Other");
            _world.Admins.Add(_admin.Name);
            _world.Join(_admin);
            _world.Join(_guest);
            _world.Join(_other);
            _admin.TownRoom = TownRoom.Tavern; _world.ExecuteText(_admin.Name, "look");
            _guest.TownRoom = TownRoom.Tavern; _world.ExecuteText(_guest.Name, "look");
            Assert.Equal(TownRoom.Tavern, _admin.TownRoom);
            Assert.Equal(TownRoom.Tavern, _guest.TownRoom);
            Assert.Equal(TownRoom.Square, _other.TownRoom);
        }

        public void Dispose() => ClassCatalogLive.Set(_previous);

        private CommandResult Run(string command) => _world.ExecuteText(_admin.Name, command);
        private static string Text(CommandResult r) =>
            string.Join("\n", r.Messages.Select(m => ColorMarkup.Strip(m.Text)));

        private BattleState Fight(string target = "skeleton")
        {
            var r = Run("kill " + target);
            var id = _world.GetPlayer(_admin.Name)!.BattleId;
            Assert.True(id != null, Text(r));
            return _world.State.Battles[id!];
        }

        private CommandResult Round(BattleState battle, bool playerAttacks)
        {
            _clock.Advance(1000);
            foreach (var u in battle.Units)
                u.NextAttackMs = u.IsMonster == !playerAttacks ? _clock.NowMs : long.MaxValue;
            return _world.TickCombat();
        }

        private int DungeonMonsterCount()
        {
            var count = 0;
            for (var y = 0; y < _world.Map.Height; y++)
                for (var x = 0; x < _world.Map.Width; x++)
                    count += _world.Map[x, y].Monsters.Count;
            return count;
        }

        [Fact]
        public void Admin_spawns_level_90_skeleton_in_tavern_and_it_stays_there()
        {
            var dungeon = DungeonMonsterCount();
            var spawned = Run("spawn skeleton 90");
            Assert.True(spawned.Ok, Text(spawned));
            var monster = Assert.Single(_world.TownMonsterRooms[TownRoom.Tavern].Monsters);
            Assert.Equal("skeleton", monster.TemplateId);
            Assert.Equal(90, monster.Level);
            Assert.Equal("", monster.PlacementId);
            Assert.False(monster.Aggressive);
            Assert.Contains("Skeleton", Text(Run("look")), StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Skeleton", Text(_world.ExecuteText(_guest.Name, "look skeleton")), StringComparison.OrdinalIgnoreCase);
            Assert.Contains(_world.BuildPlayContext(_guest.Name).Entities, e => e.Kind == "monster");
            Assert.DoesNotContain(_world.BuildPlayContext(_other.Name).Entities, e => e.Kind == "monster");

            Assert.False(_world.ExecuteText(_other.Name, "spawn skeleton 90").Ok);
            Assert.False(_world.ExecuteText(_other.Name, "kill skeleton").Ok);

            for (var i = 0; i < 10; i++)
            {
                _clock.Advance(1000);
                _world.TickCombat();
            }

            Assert.Same(monster, Assert.Single(_world.TownMonsterRooms[TownRoom.Tavern].Monsters));
            Assert.Equal(dungeon, DungeonMonsterCount());
            Assert.Null(_world.GetPlayer(_admin.Name)!.BattleId);
            Assert.Null(_world.GetTownRift(TownRoom.Tavern));
            Assert.Contains("rolling damage 0/2000", Text(Run("riftinfo")));
        }

        [Fact]
        public void Town_combat_opens_only_its_room_rift_and_damages_everyone_without_moving_them()
        {
            Assert.True(Run("godmode on").Ok);
            Assert.True(Run("spawn skeleton 90").Ok);
            Assert.True(Run("spawn goblin 1").Ok);
            var tavern = _world.TownMonsterRooms[TownRoom.Tavern];
            var npc = new MonsterSpawn { Name = "Observer", Kind = "npc", PlacementId = "test-town-npc", Hp = 100, MaxHp = 100 };
            _world.State.LivePlacement[npc.PlacementId] = new NpcPlacement
            {
                TemplateId = "goblin", MapId = _admin.TownMapId, X = _admin.X, Y = _admin.Y
            };
            _world.State.LiveNpcs.Add(npc);

            foreach (var c in new[] { _guest, _other })
            {
                c.MaxHp = 100;
                c.GearHpBonus = 0;
                c.Hp = 100;
            }

            var companion = new CompanionInstance { Id = "pet", OwnerName = _guest.Name, Hp = 100, MaxHp = 100, Area = AreaKind.Town };
            _world.GetPlayer(_guest.Name)!.Companions.Add(companion);

            // A dungeon tile is independent even if town players have matching coordinates.
            var dungeonTile = _world.Map[_admin.X, _admin.Y];
            var dungeonMonsters = dungeonTile.Monsters.ToArray();

            var battle = Fight();
            Assert.Equal(TownRoom.Tavern, battle.TownLocation);
            var units = battle.Units.Where(u => u.IsMonster).ToList();
            var skeleton = units.First(u => u.TemplateId == "skeleton");
            battle.FindUnit(_admin.Name)!.TargetId = skeleton.Id;

            // A small hit from a high-level player remains below the threshold.
            _admin.Level = 70;
            skeleton.Def = 0;
            Round(battle, true);
            Assert.Null(_world.GetTownRift(TownRoom.Tavern));
            Assert.Contains("rolling damage", Text(Run("riftinfo")));
            Assert.DoesNotContain("rolling damage 0/2000", Text(Run("riftinfo")));

            skeleton.Hp = skeleton.MaxHp;
            battle.FindUnit(_admin.Name)!.Atk = 1000;
            _admin.BaseAtk = 1000;
            for (var i = 0; i < 3 && _world.GetTownRift(TownRoom.Tavern) == null; i++)
            {
                Round(battle, true);
                battle.FindUnit(_admin.Name)!.Atk = 1000;
            }

            Assert.NotNull(_world.GetTownRift(TownRoom.Tavern));
            Assert.Empty(_world.ActiveRifts);
            var info = Text(Run("riftinfo"));
            Assert.Contains("Active Spatial Rift", info);
            Assert.Contains("Tavern", info);
            Assert.Contains("cc", info);
            Assert.Contains("rolling damage 0/2000", Text(Run("riftinfo")));

            var assistant = Character.CreateNew("Admin2");
            _world.Admins.Add(assistant.Name);
            _world.Join(assistant);
            Assert.DoesNotContain("Active Spatial Rift", Text(_world.ExecuteText(assistant.Name, "riftinfo")));

            var guestHp = _guest.Hp;
            var monsterHp = tavern.Monsters[0].Hp;
            var npcHp = npc.Hp;
            var petHp = companion.Hp;
            var positions = new[] { _admin, _guest, _other }
                .Select(c => (c.Area, c.TownRoom, c.X, c.Y)).ToArray();

            _clock.Advance(1000);
            foreach (var u in battle.Units) u.NextAttackMs = long.MaxValue;
            _world.TickCombat();
            Assert.Equal(guestHp, _guest.Hp);

            _clock.Advance(_world.Content.World!.SpatialRift.RiftTickMs - 1000);
            var tick = _world.TickCombat();

            Assert.True(_guest.Hp < guestHp, Text(tick));
            Assert.True(tavern.Monsters[0].Hp < monsterHp);
            Assert.True(npc.Hp < npcHp);
            Assert.True(companion.Hp < petHp);
            Assert.Equal(100, _other.Hp);
            Assert.Equal(_admin.MaxHp + _admin.GearHpBonus, _admin.Hp);
            Assert.Equal(positions, new[] { _admin, _guest, _other }
                .Select(c => (c.Area, c.TownRoom, c.X, c.Y)).ToArray());
            Assert.Equal(dungeonMonsters, dungeonTile.Monsters.ToArray());

            _world.ExecuteText(_admin.Name, "lang zh-TW");
            Assert.Contains("作用中的空間裂縫", Text(Run("riftinfo")));

            _clock.Advance(20000);
            _world.TickCombat();
            Assert.Null(_world.GetTownRift(TownRoom.Tavern));
        }

        [Fact]
        public void Monster_damage_in_town_counts_for_that_room_only()
        {
            Assert.True(Run("spawn skeleton 90").Ok);
            var battle = Fight();
            Round(battle, false);
            var info = Text(Run("riftinfo"));
            var match = System.Text.RegularExpressions.Regex.Match(info, @"rolling damage (\d+)/(\d+)");
            Assert.True(match.Success, info);
            Assert.True(int.Parse(match.Groups[1].Value) > 0, info);
            Assert.Equal("2000", match.Groups[2].Value);
            Assert.Empty(_world.ActiveRifts);

            var dungeonAdmin = Character.CreateNew("DungeonAdmin");
            _world.Admins.Add(dungeonAdmin.Name);
            _world.Join(dungeonAdmin);
            _world.ExecuteText(dungeonAdmin.Name, "enter");
            Assert.Contains("rolling damage 0/2000", Text(_world.ExecuteText(dungeonAdmin.Name, "riftinfo")));
        }

        [Fact]
        public void Killing_town_monster_clears_it_without_touching_dungeon_or_respawning()
        {
            var dungeonTiles = new System.Collections.Generic.List<(DungeonTile Tile, MonsterSpawn[] Monsters, int Corpses)>();
            for (var y = 0; y < _world.Map.Height; y++)
                for (var x = 0; x < _world.Map.Width; x++)
                {
                    var t = _world.Map[x, y];
                    dungeonTiles.Add((t, t.Monsters.ToArray(), t.Corpses.Count));
                }

            Assert.True(Run("spawn skeleton 90").Ok);
            var battle = Fight();
            Assert.False(Run("spawn goblin").Ok);
            var target = battle.Units.Single(u => u.IsMonster);
            _admin.Level = 90;
            _admin.BaseAtk = 200;
            target.Hp = 1;
            target.Def = 0;
            var result = Round(battle, true);
            for (var i = 0; i < 5 && _world.GetPlayer(_admin.Name)!.BattleId != null; i++)
                result = Round(battle, true);

            Assert.Null(_world.GetPlayer(_admin.Name)!.BattleId);
            Assert.Empty(_world.TownMonsterRooms[TownRoom.Tavern].Monsters);

            for (var i = 0; i < 5; i++)
            {
                _clock.Advance(120000);
                _world.TickCombat();
            }

            Assert.Empty(_world.TownMonsterRooms[TownRoom.Tavern].Monsters);
            // Dungeon respawns may change dungeon contents, but no one-off spawned skeleton should appear there.
            Assert.DoesNotContain(
                Enumerable.Range(0, _world.Map.Height).SelectMany(y =>
                    Enumerable.Range(0, _world.Map.Width).SelectMany(x => _world.Map[x, y].Monsters)),
                m => m.Level == 90);
            Assert.False(Run("kill skeleton").Ok);
        }

        [Fact]
        public void Town_victory_preserves_monsters_on_matching_dungeon_coordinates()
        {
            var dungeon = _world.Map[_admin.X, _admin.Y];
            var marker = new MonsterSpawn { Name = "Dungeon marker", Hp = 50, MaxHp = 50 };
            dungeon.Monsters.Add(marker);

            Assert.True(Run("spawn goblin 1").Ok);
            var battle = Fight("goblin");
            battle.Units.Single(u => u.IsMonster).Hp = 1;
            for (var i = 0; i < 5 && _world.GetPlayer(_admin.Name)!.BattleId != null; i++)
                Round(battle, true);

            Assert.Null(_world.GetPlayer(_admin.Name)!.BattleId);
            Assert.Empty(_world.TownMonsterRooms[TownRoom.Tavern].Monsters);
            Assert.Contains(marker, dungeon.Monsters);
        }

        [Theory]
        [InlineData(TownRoom.Square)]
        [InlineData(TownRoom.Tavern)]
        [InlineData(TownRoom.DungeonGate)]
        [InlineData(TownRoom.Arena)]
        [InlineData(TownRoom.Hall)]
        [InlineData(TownRoom.Tower)]
        [InlineData(TownRoom.Alley)]
        [InlineData(TownRoom.Temple)]
        [InlineData(TownRoom.Lodge)]
        [InlineData(TownRoom.Stage)]
        public void Spawn_and_riftinfo_work_in_every_town_room(TownRoom room)
        {
            _admin.TownRoom = room;
            var spawned = Run("spawn skeleton 90");
            Assert.True(spawned.Ok, Text(spawned));
            Assert.Single(_world.TownMonsterRooms[room].Monsters);

            var damage = new CommandResult();
            _world.RecordTownDamage(damage, room, 1999);
            Assert.Null(_world.GetTownRift(room));
            Assert.Contains("rolling damage 1999/2000", Text(Run("riftinfo")));
            _world.RecordTownDamage(damage, room, 1);
            Assert.NotNull(_world.GetTownRift(room));
            foreach (TownRoom other in Enum.GetValues(typeof(TownRoom)))
                if (other != room) Assert.Null(_world.GetTownRift(other));
            Assert.Equal(room, _admin.TownRoom);
        }
    }
}
