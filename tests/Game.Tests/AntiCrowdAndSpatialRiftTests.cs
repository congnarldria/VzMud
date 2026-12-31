using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Game.Core;
using Game.Server;
using Xunit;

namespace Game.Tests
{
    public sealed class AntiCrowdAndSpatialRiftTests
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
        public void Per_tile_cap_is_10_real_players_only_and_crowding_counts_all_bodies_in_two_tiers()
        {
            var clock = new ManualGameClock();
            var world = new GameWorld(1201, clock, 1000);
            Assert.Null(world.ApplyContent(new ContentFolderStore(RepoContentDir()).Load()));

            // Place 5 monsters on (2,1) -> monsters do NOT count toward the 10-player occupancy cap,
            // but DO count toward all-bodies Crowded (>4) / Very Crowded (>10) tiers!
            for (var i = 0; i < 5; i++)
                world.Map[2, 1].Monsters.Add(new MonsterSpawn { TemplateId = "goblin", Name = "Goblin", Hp = 20, MaxHp = 20 });

            Assert.Equal(0, world.CountSettledOnDungeonTile(2, 1));
            var malus1 = world.GetCrowdingMalus(2, 1, out var tag1, out _);
            Assert.True(malus1 > 0);
            Assert.Equal("(Crowded)", tag1);

            for (var i = 0; i < 6; i++)
                world.Map[2, 1].Monsters.Add(new MonsterSpawn { TemplateId = "goblin", Name = "Goblin", Hp = 20, MaxHp = 20 });

            var malus2 = world.GetCrowdingMalus(2, 1, out var tag2, out _);
            Assert.True(malus2 > malus1);
            Assert.Equal("(Very Crowded)", tag2);
        }

        [Fact]
        public void Multi_party_reward_split_and_heartbeat_message_aggregation_and_reinforcement_work()
        {
            var clock = new ManualGameClock();
            var world = new GameWorld(1202, clock, 1000);
            Assert.Null(world.ApplyContent(new ContentFolderStore(RepoContentDir()).Load()));

            // Multi-party reward split: only top damage party gets loot & full XP
            var shares = world.ComputePartyRewardShares(new Dictionary<string, int> { ["partyA"] = 120, ["partyB"] = 45 });
            Assert.True(shares["partyA"].GetsLoot);
            Assert.Equal(1.0, shares["partyA"].XpMultiplier);
            Assert.False(shares["partyB"].GetsLoot);
            Assert.True(shares["partyB"].XpMultiplier < 0.5);

            // Message aggregation
            var agg = world.AggregateHeartbeatLines(
                new[] { "A attacks the goblin.", "B attacks the goblin.", "C attacks the goblin.", "D rests." },
                " attacks the goblin.");
            Assert.Contains("3 adventurers attacks the goblin.", agg);
            Assert.Contains("D rests.", agg);

            // Crowd reinforcement spawns patrol when > 8 real players are in dungeon
            for (var i = 1; i <= 9; i++)
            {
                var p = Character.CreateNew("Zerg" + i);
                world.Join(p);
                world.ExecuteText(p.Name, "enter");
            }
            clock.Advance(61_000);
            var tick = world.TickCombat();
            Assert.Contains("reinforcement patrol", string.Join(" ", tick.Messages.Select(m => m.Text)), StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void Spatial_rift_triggers_damages_everyone_grows_radius_with_falloff_allows_escape_and_responds_to_ward_and_stabilize()
        {
            var clock = new ManualGameClock();
            var world = new GameWorld(1203, clock, 1000);
            Assert.Null(world.ApplyContent(new ContentFolderStore(RepoContentDir()).Load()));

            var p1 = Character.CreateNew("Caster");
            p1.Hp = 100; p1.MaxHp = 100;
            p1.SkillLevels["stabilize-space"] = 2;
            p1.SkillLevels["rift-resonance"] = 1;
            var p2 = Character.CreateNew("Warded");
            p2.Hp = 100; p2.MaxHp = 100;
            p2.SkillLevels["rift-ward"] = 4;

            world.Join(p1);
            world.Join(p2);
            world.ExecuteText("Caster", "enter");
            world.ExecuteText("Warded", "enter");

            var mon = new MonsterSpawn { TemplateId = "goblin", Name = "Goblin", Hp = 100, MaxHp = 100 };
            world.Map[1, 1].Monsters.Add(mon);

            // Overload (1,1) twice -> creates rift and grows it to Size 2 (radius 1!)
            var rRes = new CommandResult();
            var cfg = world.Content.World!.SpatialRift;
            var threshold = cfg.BaseOverloadThreshold + world.Map[1, 1].Depth * cfg.PerDepthThreshold;
            world.RecordTileDamage(rRes, 1, 1, threshold);
            Assert.Single(world.ActiveRifts);
            world.RecordTileDamage(rRes, 1, 1, threshold);
            Assert.Equal(2, world.ActiveRifts["1,1"].Size);

            // Tick damages EVERYONE (players AND monsters!), and Rift Ward reduces damage for p2!
            clock.Advance(cfg.RiftTickMs);
            world.TickCombat();
            Assert.True(p1.Hp < 100);
            Assert.True(p2.Hp > p1.Hp); // Rift Ward reduced damage
            Assert.True(mon.Hp < 100);  // Monsters are damaged too!
            Assert.Contains("rift-resonance", p1.RevealedMysterySkills); // Mystery skill revealed in large rift!

            // Radius 1 falloff: adjacent tile (2,1) takes less damage than center (1,1)
            var fCenter = world.GetRiftDamageFactorAt(1, 1, out _);
            var fAdj = world.GetRiftDamageFactorAt(2, 1, out _);
            var fFar = world.GetRiftDamageFactorAt(3, 1, out _);
            Assert.True(fCenter > fAdj && fAdj > 0);
            Assert.Equal(0.0, fFar);

            // Moving out of radius escapes damage
            p1.X = 3; p1.Y = 1;
            var hpBefore = p1.Hp;
            clock.Advance(cfg.RiftTickMs);
            world.TickCombat();
            Assert.Equal(hpBefore, p1.Hp);

            // Stabilize Space shrinks/calms the rift
            p1.X = 1; p1.Y = 1;
            var stab = world.ExecuteText("Caster", "stabilize");
            Assert.True(stab.Ok);

            // Rift expires cleanly after duration
            clock.Advance(20_000);
            world.TickCombat();
            Assert.Empty(world.ActiveRifts);
        }
    }
}
