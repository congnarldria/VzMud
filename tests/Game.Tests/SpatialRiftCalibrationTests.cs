using System;
using System.IO;
using System.Linq;
using Game.Core;
using Game.Server;
using Xunit;
using Xunit.Abstractions;

namespace Game.Tests
{
    public sealed class SpatialRiftCalibrationTests
    {
        private readonly ITestOutputHelper _output;
        public SpatialRiftCalibrationTests(ITestOutputHelper output) { _output = output; }

        private sealed class Fixture
        {
            public ManualGameClock Clock = new ManualGameClock();
            public GameWorld World;
            public Character C;
            public PlayerState P => World.GetPlayer(C.Name)!;
            public DungeonTile Tile => World.Map[C.X, C.Y];

            public Fixture(bool admin = true)
            {
                var dir = new DirectoryInfo(AppContext.BaseDirectory);
                while (dir != null && !File.Exists(Path.Combine(dir.FullName, "content", "world.json")))
                    dir = dir.Parent;
                Assert.NotNull(dir);

                World = new GameWorld(8080, Clock, 1800);
                Assert.Null(World.ApplyContent(new ContentFolderStore(Path.Combine(dir!.FullName, "content")).Load()));
                C = Character.CreateNew(admin ? "cc" : "Guest");
                if (admin) World.Admins.Add(C.Name);
                World.Join(C);
                Run("enter");
                Assert.Equal(AreaKind.Dungeon, C.Area);
                Tile.Monsters.Clear();
                Tile.Depth = 2;
            }

            public CommandResult Run(string cmd) => World.ExecuteText(C.Name, cmd);

            public BattleState Fight(string target = "")
            {
                var r = Run("kill " + target);
                Assert.True(P.BattleId != null, Text(r));
                return World.State.Battles[P.BattleId!];
            }

            public void Round(BattleState battle, bool playerAttacks)
            {
                Clock.Advance(1800);
                foreach (var u in battle.Units)
                    u.NextAttackMs = u.IsMonster == !playerAttacks ? Clock.NowMs : long.MaxValue;
                World.TickCombat();
            }
        }

        private static string Text(CommandResult r) =>
            string.Join("\n", r.Messages.Select(m => ColorMarkup.Strip(m.Text)));

        [Fact]
        public void Default_and_content_thresholds_are_uniform_across_depths()
        {
            var f = new Fixture();
            Assert.Equal(2000, new SpatialRiftConfig().BaseOverloadThreshold);
            Assert.Equal(2000, f.World.Content.World!.SpatialRift.BaseOverloadThreshold);
            Assert.Equal(0, f.World.Content.World.SpatialRift.PerDepthThreshold);
            foreach (var depth in new[] { 1, 2, 5, 99 })
            {
                f.Tile.Depth = depth;
                Assert.Contains("rolling damage 0/2000", Text(f.Run("riftinfo")));
            }

            f.Run("lang zh-TW");
            Assert.Contains("過載門檻：2000", Text(f.Run("riftinfo")));
        }

        [Theory]
        [InlineData(1)]
        [InlineData(10)]
        [InlineData(30)]
        [InlineData(60)]
        public void Low_and_mid_level_fights_do_not_reach_the_threshold(int level)
        {
            var f = new Fixture();
            f.C.Level = level;
            var attackPerLevel = 2;
            f.C.BaseAtk = 8 + (level - 1) * attackPerLevel;
            Assert.True(f.Run("godmode on").Ok);
            Assert.True(f.Run("spawn goblin " + Math.Min(level, 30)).Ok);
            Assert.True(f.Run("spawn skeleton " + Math.Min(level, 30)).Ok);
            var battle = f.Fight();

            for (var i = 0; i < 6; i++)
            {
                f.Round(battle, false);
                f.Round(battle, true);
                Assert.Empty(f.World.ActiveRifts);
                if (f.P.BattleId == null) break;
            }
        }

        [Fact]
        public void Repeated_low_level_damage_at_old_threshold_never_creates_a_rift()
        {
            var f = new Fixture();
            for (var i = 0; i < 20; i++)
            {
                f.Clock.Advance(1000);
                f.World.RecordTileDamage(new CommandResult(), f.C.X, f.C.Y, 100);
            }
            Assert.Empty(f.World.ActiveRifts);
            Assert.Contains("rolling damage 700/2000", Text(f.Run("riftinfo")));
        }

        [Theory]
        [InlineData(80)]
        [InlineData(90)]
        public void High_level_spawned_monster_triggers_rift_against_god_admin(int level)
        {
            var f = new Fixture();
            Assert.True(f.Run("godmode on").Ok);
            var spawned = f.Run("spawn skeleton " + level);
            Assert.True(spawned.Ok, Text(spawned));
            var monster = Assert.Single(f.Tile.Monsters);
            Assert.Equal(level, monster.Level);
            Assert.Equal("", monster.PlacementId);

            var battle = f.Fight("skeleton");
            f.Round(battle, false);
            Assert.Empty(f.World.ActiveRifts); // Requires sustained attacks, not a single hit.
            Assert.Contains("skeleton", Text(f.Run("riftinfo")), StringComparison.OrdinalIgnoreCase);

            for (var i = 0; i < 3 && f.World.ActiveRifts.Count == 0; i++)
                f.Round(battle, false);

            Assert.Single(f.World.ActiveRifts);
            Assert.Equal(0, f.C.Deaths);
            Assert.Equal(f.C.MaxHp + f.C.GearHpBonus, f.C.Hp);
            Assert.Contains("Active Spatial Rift", Text(f.Run("riftinfo")));
        }

        [Fact]
        public void Threshold_matches_a_fully_geared_level_60_reference_build()
        {
            var f = new Fixture();
            var c = f.C;
            c.Level = 60;
            c.ClassId = "assassin";
            c.BaseAtk = 8 + 59 * 2;
            c.Luk = 10 + (int)Math.Round(59 * 0.5668);
            var weapon = new Item
            {
                Name = "Reference Dagger", ShortId = "rogue-stiletto", GearType = "dagger",
                Kind = ItemKind.Weapon, Depth = 5, AtkBonus = 12,
                QualityId = "godforged", UpgradeLevel = 10
            };
            for (var i = 0; i < 3; i++)
                weapon.Enchantments.Add(new AppliedEnchantment { Id = "sharpness", Power = 5 });
            for (var i = 0; i < 5; i++)
                weapon.Sockets.Add("flawless:diamond");
            weapon.SocketCount = 5;
            EffectRuntime.RecomputeItem(weapon);
            c.Weapon = weapon;

            var unit = new BattleUnit { Atk = c.BaseAtk };
            BattleEngine.CopyCharacterLoadout(unit, c);
            unit.Statuses.Add(new ActiveStatus { Id = "berserk" });
            unit.Statuses.Add(new ActiveStatus { Id = "haste" });
            var hit = EffectRuntime.EffectiveAtk(unit, c);
            var affinity = AffinityCatalogLive.Current.Resolve(c, weapon);
            var crit = Math.Min(100, 8 + c.Luk / 4 + (int)Math.Round(affinity.CritBonus)) / 100.0;
            var interval = EffectRuntime.AttackIntervalMs(unit, 1800);
            var hits = 6000 / interval + 1;
            var expected = hits * (hit + crit * (hit / 2));
            _output.WriteLine($"weapon={weapon.AtkBonus}, hit={hit}, crit={crit}, interval={interval}, hits={hits}, expected={expected}");

            Assert.InRange(expected, 1500.0, 2000.0);
            Assert.True(new SpatialRiftConfig().BaseOverloadThreshold >= expected);
        }

        [Theory]
        [InlineData("spawn skeleton 90")]
        [InlineData("spawn")]
        [InlineData("spawn nonexistent 1")]
        public void Non_admins_cannot_spawn(string command)
        {
            var f = new Fixture(admin: false);
            var r = f.Run(command);
            Assert.False(r.Ok);
            Assert.Contains(Loc.T("en", "error.notAdmin"), Text(r));
            Assert.Empty(f.Tile.Monsters);
        }

        [Fact]
        public void Spawn_validates_input_supports_chinese_and_limits_the_tile()
        {
            var f = new Fixture();
            foreach (var bad in new[] { "spawn", "spawn unknown 5", "spawn person 5", "spawn goblin 0",
                         "spawn goblin 100", "spawn goblin abc", "spawn goblin -1", "spawn goblin 2 3" })
                Assert.False(f.Run(bad).Ok, bad);
            Assert.Empty(f.Tile.Monsters);

            Assert.True(f.Run("spawn goblin 1").Ok);
            Assert.Equal(13, f.Tile.Monsters[0].Hp);
            Assert.Equal(5, f.Tile.Monsters[0].Atk);

            f.Run("lang zh-TW");
            var zh = f.Run("spawn skeleton 90");
            Assert.True(zh.Ok, Text(zh));
            Assert.Contains("等級 90", Text(zh));
            Assert.True(f.Run("spawn slime").Ok);
            Assert.True(f.Run("spawn goblin 2").Ok);
            Assert.False(f.Run("spawn goblin 2").Ok);
            Assert.Equal(4, f.Tile.Monsters.Count);

            f.Fight();
            Assert.False(f.Run("spawn goblin 2").Ok);
        }
    }
}
