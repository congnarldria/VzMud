using System;
using System.IO;
using System.Linq;
using Game.Core;
using Game.Server;
using Xunit;

namespace Game.Tests
{
    public sealed class EdgeMapAndStatesTests
    {
        private static string RepoContentDir()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                var candidate = Path.Combine(dir.FullName, "content");
                if (Directory.Exists(candidate) && File.Exists(Path.Combine(candidate, "world.json")))
                    return candidate;
                dir = dir.Parent;
            }
            throw new DirectoryNotFoundException("Could not locate content/ folder.");
        }

        [Fact]
        public void Shared_edges_and_doors_open_close_unlock_and_preserve_coordinates()
        {
            var clock = new ManualGameClock();
            var world = new GameWorld(701, clock, 1000);
            Assert.Null(world.ApplyContent(new ContentFolderStore(RepoContentDir()).Load()));

            // Neighbours share the exact same TileEdge instance
            var eFromLeft = world.Map.GetEdge(5, 3, Direction.East);
            var eFromRight = world.Map.GetEdge(6, 3, Direction.West);
            Assert.Same(eFromLeft, eFromRight);
            Assert.Equal(EdgeKind.Door, eFromLeft.Kind);
            Assert.Equal(DoorState.Closed, eFromLeft.DoorState);

            var ch = Character.CreateNew("DoorWalker");
            world.Join(ch);
            world.ExecuteText("DoorWalker", "enter");
            ch.X = 5; ch.Y = 3; ch.Facing = Direction.East;

            // Closed door blocks movement
            var blocked = world.ExecuteText("DoorWalker", "e");
            Assert.False(blocked.Ok);
            Assert.Equal(5, ch.X);

            // Open door updates shared edge and allows movement
            var opened = world.ExecuteText("DoorWalker", "open door e");
            Assert.True(opened.Ok);
            Assert.Equal(DoorState.Open, eFromRight.DoorState);

            var moved = world.ExecuteText("DoorWalker", "e");
            Assert.True(moved.Ok);
            Assert.Equal(6, ch.X);

            // Close door from the other side
            var closed = world.ExecuteText("DoorWalker", "close door w");
            Assert.True(closed.Ok);
            Assert.Equal(DoorState.Closed, eFromLeft.DoorState);

            // Locked door at (10,3) east requires iron-key
            ch.X = 10; ch.Y = 3; ch.Facing = Direction.East;
            var failUnlock = world.ExecuteText("DoorWalker", "unlock door e");
            Assert.False(failUnlock.Ok);

            ch.Inventory.Add(new Item { Id = "iron-key", Name = "Iron Key", Kind = ItemKind.Potion });
            var okUnlock = world.ExecuteText("DoorWalker", "unlock door e");
            Assert.True(okUnlock.Ok);
            Assert.Equal(DoorState.Closed, world.Map.GetEdge(10, 3, Direction.East).DoorState);
        }

        [Fact]
        public void Pure_ascii_ansi_map_has_no_unicode_box_chars_and_works_with_color_off()
        {
            var clock = new ManualGameClock();
            var world = new GameWorld(702, clock, 1000);
            Assert.Null(world.ApplyContent(new ContentFolderStore(RepoContentDir()).Load()));

            var ch = Character.CreateNew("Mapper");
            world.Join(ch);
            world.ExecuteText("Mapper", "enter");

            var local = world.ExecuteText("Mapper", "map");
            Assert.True(local.Ok);
            var raw = string.Join("\n", local.Messages.Select(m => m.Text));
            var plain = ColorMarkup.Strip(raw);

            // Must contain pure ASCII grid borders and self facing arrow
            Assert.Contains("+---+", plain);
            Assert.Contains(">", plain);
            Assert.Contains("Legend:", plain);

            // Zero Unicode box-drawing characters (U+2500..U+257F) so CJK fonts never misalign
            foreach (var c in plain)
            {
                Assert.False(c >= '\u2500' && c <= '\u257F', $"Found box-drawing char U+{(int)c:X4}");
            }

            // ANSI render contains escape codes; color off (Strip) is clean plain ASCII
            var ansi = ColorMarkup.ToAnsi(raw, true);
            Assert.Contains("\x1b[", ansi);

            var full = world.ExecuteText("Mapper", "map full");
            Assert.True(full.Ok);
            Assert.Contains("+---+", ColorMarkup.Strip(string.Join("\n", full.Messages.Select(m => m.Text))));
        }

        [Fact]
        public void Hidden_states_never_leak_in_snapshot_or_look_and_rogue_can_perceive_disarm_and_mark()
        {
            var clock = new ManualGameClock();
            var world = new GameWorld(703, clock, 1000);
            Assert.Null(world.ApplyContent(new ContentFolderStore(RepoContentDir()).Load()));

            var warrior = Character.CreateNew("Tank");
            warrior.ClassId = "warrior";
            var rogue = Character.CreateNew("Scout");
            rogue.ClassId = "rogue";
            world.Join(warrior);
            world.Join(rogue);
            world.ExecuteText("Tank", "enter");
            world.ExecuteText("Scout", "enter");

            // Place a hidden trap on (2,1)
            world.Map[2, 1].States.Add(new TileStateInstance
            {
                Id = "test-trap-1",
                DefId = "pressure-plate",
                Hazardous = true,
                Visibility = SightKinds.TrapSight,
                En = "Pressure Plate Trap",
                Zh = "踏板機關",
                TriggerEn = "Click! A blade snaps!",
                TriggerZh = "喀嚓！利刃彈出！",
                Glyph = "^",
                ColorKey = "map.trap",
                Damage = 5,
                Disarmable = true
            });

            // Warrior (no trapSight) must NOT see the hidden trap in JSON snapshot or look tile
            var tankSnap = world.BuildSnapshot("Tank");
            var tankTile = tankSnap.Tiles.First(t => t.X == 2 && t.Y == 1);
            Assert.Empty(tankTile.VisibleStates);
            var tankLook = ColorMarkup.Strip(string.Join("\n", world.ExecuteText("Tank", "look tile e").Messages.Select(m => m.Text)));
            Assert.DoesNotContain("Pressure Plate", tankLook);

            // Rogue (has trapSight radius >= 2) DOES see it in snapshot and look tile
            var rogueSnap = world.BuildSnapshot("Scout");
            var rogueTile = rogueSnap.Tiles.First(t => t.X == 2 && t.Y == 1);
            Assert.Single(rogueTile.VisibleStates);
            Assert.Equal("pressure-plate", rogueTile.VisibleStates[0].DefId);
            var rogueLook = ColorMarkup.Strip(string.Join("\n", world.ExecuteText("Scout", "look tile e").Messages.Select(m => m.Text)));
            Assert.Contains("Pressure Plate", rogueLook);

            // Rogue can disarm it
            var disarm = world.ExecuteText("Scout", "disarm trap e");
            Assert.True(disarm.Ok);
            Assert.True(world.Map[2, 1].States.First(s => s.Id == "test-trap-1").Disarmed);
        }

        [Fact]
        public void Hazard_density_curve_is_zero_on_depth_1_and_2_rare_on_3_4_and_higher_on_dangerous_dungeons()
        {
            var clock = new ManualGameClock();
            var world = new GameWorld(704, clock, 1000);
            Assert.Null(world.ApplyContent(new ContentFolderStore(RepoContentDir()).Load()));

            int CountHazards(DungeonMap m)
            {
                var c = 0;
                for (var y = 0; y < m.Height; y++)
                    for (var x = 0; x < m.Width; x++)
                        c += m[x, y].States.Count(s => s.Hazardous);
                foreach (var kv in m.Edges.All)
                    c += kv.Value.States.Count(s => s.Hazardous);
                return c;
            }

            // Depth 1 & 2 MUST have ZERO hazardous traps across many seeds
            for (var seed = 1; seed <= 10; seed++)
            {
                var m1 = DungeonMap.CreateDefault();
                world.PopulateStatesForMap(m1, depth: 1, danger: 1.0, seed: seed);
                Assert.Equal(0, CountHazards(m1));

                var m2 = DungeonMap.CreateDefault();
                world.PopulateStatesForMap(m2, depth: 2, danger: 1.0, seed: seed);
                Assert.Equal(0, CountHazards(m2));
            }

            // Depth 3 normal vs Depth 5 dangerous (danger 2.5): dangerous dungeon has significantly more hazards
            var totalD3 = 0;
            var totalD5Dangerous = 0;
            for (var seed = 1; seed <= 25; seed++)
            {
                var m3 = DungeonMap.CreateDefault();
                world.PopulateStatesForMap(m3, depth: 3, danger: 1.0, seed: seed);
                totalD3 += CountHazards(m3);

                var m5 = DungeonMap.CreateDefault();
                world.PopulateStatesForMap(m5, depth: 5, danger: 2.5, seed: seed);
                totalD5Dangerous += CountHazards(m5);
            }
            Assert.True(totalD5Dangerous > totalD3 * 2, $"Expected dangerous depth-5 ({totalD5Dangerous}) >> normal depth-3 ({totalD3})");
        }
    }
}
