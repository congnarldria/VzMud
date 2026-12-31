using System;
using System.IO;
using System.Linq;
using Game.Core;
using Game.Server;
using Xunit;

namespace Game.Tests
{
    public sealed class ProfileSensingAndMapMemoryTests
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
        public void Affiliations_and_guild_show_in_profile_from_anywhere_and_hide_hp_and_location()
        {
            var clock = new ManualGameClock();
            var world = new GameWorld(901, clock, 1000);
            Assert.Null(world.ApplyContent(new ContentFolderStore(RepoContentDir()).Load()));

            var a = Character.CreateNew("HeroA");
            var b = Character.CreateNew("HeroB");
            world.Join(a);
            world.Join(b);

            Assert.True(world.ExecuteText("HeroA", "faction join dawn-watch").Ok);
            Assert.True(world.ExecuteText("HeroA", "nation join valen").Ok);
            Assert.True(world.ExecuteText("HeroA", "guild create Silver Blades").Ok);
            Assert.True(world.ExecuteText("HeroA", "guild invite HeroB").Ok);
            Assert.True(world.ExecuteText("HeroB", "guild join Silver Blades").Ok);
            Assert.True(world.ExecuteText("HeroA", "describe Seeker of ancient vaults").Ok);

            // HeroB enters dungeon, HeroA stays in town -> finger works from anywhere, even if offline
            world.ExecuteText("HeroB", "enter");
            world.Leave("HeroA");

            var prof = ColorMarkup.Strip(string.Join("\n", world.ExecuteText("HeroB", "finger HeroA").Messages.Select(m => m.Text)));
            Assert.Contains("HeroA", prof);
            Assert.Contains("Dawn Watch", prof);
            Assert.Contains("Silver Blades", prof);
            Assert.Contains("Freehold of Valen", prof);
            Assert.Contains("Seeker of ancient vaults", prof);
            Assert.Contains("Offline", prof);
            Assert.DoesNotContain("HP", prof);
            Assert.DoesNotContain("(1,3)", prof);
        }

        [Fact]
        public void Dynamic_tile_traces_scale_with_read_tracks_tiers_and_decay()
        {
            var clock = new ManualGameClock();
            var world = new GameWorld(902, clock, 1000);
            Assert.Null(world.ApplyContent(new ContentFolderStore(RepoContentDir()).Load()));

            var runner = Character.CreateNew("Runner");
            runner.FactionId = "dawn-watch";
            runner.Hp = runner.MaxHp - 2; // wounded
            var tracker = Character.CreateNew("Tracker");
            world.Join(runner);
            world.Join(tracker);

            world.ExecuteText("Runner", "enter");
            world.ExecuteText("Runner", "e"); // leaves trace on (1,1)
            world.ExecuteText("Tracker", "enter");

            // Tier 1: only says someone passed recently
            tracker.SkillLevels["read-tracks"] = 1;
            var t1 = ColorMarkup.Strip(string.Join(" ", world.ExecuteText("Tracker", "tracks").Messages.Select(m => m.Text)));
            Assert.Contains("someone passed recently", t1);
            Assert.DoesNotContain("heading", t1);

            // Tier 5: reveals time, direction, count, kind, species, wounded, level band, faction
            tracker.SkillLevels["read-tracks"] = 5;
            var t5 = ColorMarkup.Strip(string.Join(" ", world.ExecuteText("Tracker", "tracks").Messages.Select(m => m.Text)));
            Assert.Contains("heading east", t5);
            Assert.Contains("wounded", t5);
            Assert.Contains("dawn-watch", t5);

            // Traces decay after TraceDecaySeconds (600s)
            clock.Advance(610_000);
            var decayed = ColorMarkup.Strip(string.Join(" ", world.ExecuteText("Tracker", "tracks").Messages.Select(m => m.Text)));
            Assert.Contains("no recent tracks", decayed);
        }

        [Fact]
        public void Dungeon_map_visibility_and_memory_rules_hide_unsensed_occupants_and_door_states()
        {
            var clock = new ManualGameClock();
            var world = new GameWorld(903, clock, 1000);
            Assert.Null(world.ApplyContent(new ContentFolderStore(RepoContentDir()).Load()));

            var walker = Character.CreateNew("Walker");
            world.Join(walker);
            world.ExecuteText("Walker", "enter");

            // Explore (2,1) and (3,1) (where a monster sits) then return to (1,1)
            world.ExecuteText("Walker", "e");
            world.ExecuteText("Walker", "w");
            world.Map[2, 1].Monsters.Add(new MonsterSpawn { TemplateId = "goblin", Name = "Goblin", Hp = 10, MaxHp = 10 });

            // Without Beast Sense, snapshot for (2,1) MUST NOT leak the monster!
            var snapNoSense = world.BuildSnapshot("Walker");
            var tile21 = snapNoSense.Tiles.First(t => t.X == 2 && t.Y == 1);
            Assert.True(tile21.Explored);
            Assert.False(tile21.HasMonster);
            Assert.Equal(0, tile21.MonsterCount);

            // With Beast Sense, monster IS live-sensed with SensedBy tag!
            walker.SkillLevels["beast-sense"] = 2;
            var snapSensed = world.BuildSnapshot("Walker");
            var tile21Sensed = snapSensed.Tiles.First(t => t.X == 2 && t.Y == 1);
            Assert.True(tile21Sensed.HasMonster);
            Assert.Equal("beast-sense", tile21Sensed.SensedBy);

            // Door state on explored non-current tile is static "door" (unknown state)
            walker.X = 5; walker.Y = 3;
            world.ExecuteText("Walker", "look");
            var snapOnDoor = world.BuildSnapshot("Walker");
            Assert.Equal("door-closed", snapOnDoor.Tiles.First(t => t.X == 5 && t.Y == 3).EdgeE);

            walker.X = 1; walker.Y = 1;
            var snapAway = world.BuildSnapshot("Walker");
            Assert.Equal("door", snapAway.Tiles.First(t => t.X == 5 && t.Y == 3).EdgeE);
        }

        [Fact]
        public void Qualitative_sensing_descriptions_have_no_exact_percentages_and_admin_skillinfo_works()
        {
            var clock = new ManualGameClock();
            var world = new GameWorld(904, clock, 1000);
            var pack = new ContentFolderStore(RepoContentDir()).Load();
            Assert.Null(world.ApplyContent(pack));

            foreach (var s in pack.World.SensingSkills)
            {
                Assert.DoesNotContain("%", s.DescEn);
                Assert.DoesNotContain("%", s.DescZh);
                Assert.DoesNotContain("ms", s.DescEn);
            }

            var admin = Character.CreateNew("Admin");
            world.Join(admin);
            var info = ColorMarkup.Strip(string.Join(" ", world.ExecuteText("Admin", "skillinfo scry").Messages.Select(m => m.Text)));
            Assert.Contains("mana=10", info);
        }
    }
}
