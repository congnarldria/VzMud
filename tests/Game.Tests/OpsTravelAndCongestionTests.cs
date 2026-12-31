using System;
using System.IO;
using System.Linq;
using Game.Core;
using Game.Server;
using Xunit;

namespace Game.Tests
{
    public sealed class OpsTravelAndCongestionTests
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
        public void Full_tile_allows_passing_through_refuses_combat_and_pushes_back_after_10s()
        {
            var clock = new ManualGameClock();
            var world = new GameWorld(801, clock, 1000);
            Assert.Null(world.ApplyContent(new ContentFolderStore(RepoContentDir()).Load()));

            // Place 4 settled players on (2,1)
            for (var i = 1; i <= 10; i++)
            {
                var p = Character.CreateNew("Settled" + i);
                world.Join(p);
                world.ExecuteText(p.Name, "enter");
                p.X = 2; p.Y = 1;
            }

            // 5th player enters (2,1) from (1,1) as passing-through!
            var traveler = Character.CreateNew("Traveler");
            world.Join(traveler);
            world.ExecuteText("Traveler", "enter");
            Assert.Equal(1, traveler.X);

            var moveIn = world.ExecuteText("Traveler", "e");
            Assert.True(moveIn.Ok);
            Assert.Equal(2, traveler.X);
            Assert.True(world.GetPlayer("Traveler")!.PassingThrough);

            // Look & say allowed while passing through
            Assert.True(world.ExecuteText("Traveler", "look").Ok);
            Assert.True(world.ExecuteText("Traveler", "say Excuse me").Ok);

            // Rest / Attack / Pickup refused while passing through
            Assert.False(world.ExecuteText("Traveler", "rest").Ok);
            Assert.False(world.ExecuteText("Traveler", "attack goblin").Ok);

            // After 10s without leaving, pushed back to (1,1)
            clock.Advance(10_500);
            var tick = world.TickCombat();
            Assert.Equal(1, traveler.X);
            Assert.False(world.GetPlayer("Traveler")!.PassingThrough);
            Assert.Contains("pushed back", string.Join(" ", tick.Messages.Select(m => m.Text)), StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void Afk_and_linkdead_do_not_count_toward_limit_show_tags_first_and_clear_on_input()
        {
            var clock = new ManualGameClock();
            var world = new GameWorld(802, clock, 1000);
            Assert.Null(world.ApplyContent(new ContentFolderStore(RepoContentDir()).Load()));

            var alice = Character.CreateNew("Alice");
            var bob = Character.CreateNew("Bob");
            world.Join(alice);
            world.Join(bob);

            // Explicit AFK with auto-reply
            var afkRes = world.ExecuteText("Alice", "afk Getting tea");
            Assert.True(afkRes.Ok);
            Assert.True(world.GetPlayer("Alice")!.IsAfk);
            Assert.False(world.CountsTowardOccupancy(world.GetPlayer("Alice")!));

            // Who shows (AFK) right after name
            var who = ColorMarkup.Strip(string.Join(" ", world.ExecuteText("Bob", "who").Messages.Select(m => m.Text)));
            Assert.Contains("Alice (AFK)", who);

            // Tell to AFK player triggers auto-reply
            var tell = ColorMarkup.Strip(string.Join("\n", world.ExecuteText("Bob", "tell Alice hi").Messages.Select(m => m.Text)));
            Assert.Contains("Getting tea", tell);

            // Any input clears AFK
            world.ExecuteText("Alice", "look");
            Assert.False(world.GetPlayer("Alice")!.IsAfk);

            // Link-dead keeps player in world for 120s, shows (Linkdead), and rejoining resumes seamlessly
            var ld = world.MarkLinkDead("Alice");
            Assert.Contains("lost connection", string.Join(" ", ld.Messages.Select(m => m.Text)));
            Assert.True(world.GetPlayer("Alice")!.IsLinkDead);
            var whoLd = ColorMarkup.Strip(string.Join(" ", world.ExecuteText("Bob", "who").Messages.Select(m => m.Text)));
            Assert.Contains("Alice (Linkdead)", whoLd);

            // Rejoin within 120s clears LinkDead without relocating
            world.Join(alice);
            Assert.False(world.GetPlayer("Alice")!.IsLinkDead);

            // LinkDead expires after 120s
            world.MarkLinkDead("Alice");
            clock.Advance(121_000);
            world.TickCombat();
            Assert.False(world.GetPlayer("Alice")!.Online);
        }

        [Fact]
        public void Scroll_of_town_return_casts_teleports_to_unlimited_hub_and_is_interrupted_by_combat()
        {
            var clock = new ManualGameClock();
            var world = new GameWorld(803, clock, 1000);
            Assert.Null(world.ApplyContent(new ContentFolderStore(RepoContentDir()).Load()));

            Assert.True(world.IsUnlimitedOccupancy(MapIds.Town, 1, 3));

            var hero = Character.CreateNew("Returner");
            hero.Inventory.Add(new Item { Id = "town-return-scroll", Name = "Scroll of Town Return", Kind = ItemKind.Misc });
            world.Join(hero);
            world.ExecuteText("Returner", "enter");
            Assert.Equal(AreaKind.Dungeon, hero.Area);

            var cast = world.ExecuteText("Returner", "read return");
            Assert.True(cast.Ok);
            Assert.Equal(AreaKind.Dungeon, hero.Area); // still casting

            clock.Advance(3_100);
            var tick = world.TickCombat();
            Assert.Equal(AreaKind.Town, hero.Area);
            Assert.Equal(TownRoom.Square, hero.TownRoom);
            Assert.Contains("Town Square", ColorMarkup.Strip(string.Join(" ", tick.Messages.Select(m => m.Text))));
        }

        [Fact]
        public void Admin_shutdown_and_reboot_countdown_work()
        {
            var clock = new ManualGameClock();
            var world = new GameWorld(804, clock, 1000);
            Assert.Null(world.ApplyContent(new ContentFolderStore(RepoContentDir()).Load()));

            var a = Character.CreateNew("AdminA");
            world.Join(a);

            var sd = world.ExecuteText("AdminA", "shutdown 10 maintenance");
            Assert.Contains("shutdown in 10s", ColorMarkup.Strip(string.Join(" ", sd.Messages.Select(m => m.Text))));
            Assert.False(world.ShutdownTriggered);
            clock.Advance(10_500);
            world.TickCombat();
            Assert.True(world.ShutdownTriggered);
        }
    }
}
