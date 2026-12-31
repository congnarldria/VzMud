using System;
using System.Linq;
using System.Reflection;
using Game.Core;
using Xunit;

namespace Game.Tests
{
    public sealed class AdminGodModeTests
    {
        private sealed class Fixture
        {
            public ManualGameClock Clock = new ManualGameClock();
            public GameWorld World;
            public Character Character;
            public PlayerState Player => World.GetPlayer(Character.Name)!;
            public DungeonTile Tile => World.Map[Character.X, Character.Y];
            public SpatialRiftConfig Rift => World.State.Content.World!.SpatialRift;
            public string Key => DungeonMap.Key(Character.X, Character.Y);

            public Fixture(bool admin = true)
            {
                World = new GameWorld(4242, Clock, 1000);
                Character = Character.CreateNew(admin ? "cc" : "Guest");
                if (admin) World.Admins.Add(Character.Name);
                World.Join(Character);
                World.ExecuteText(Character.Name, "enter");
                Assert.Equal(AreaKind.Dungeon, Character.Area);
                Tile.Monsters.Clear();
                Character.MaxHp = 100;
                Character.GearHpBonus = 0;
                Character.Hp = 100;
                Character.BaseDef = 3;
                Character.Level = 5;

                Rift.BaseOverloadThreshold = 60;
                Rift.PerDepthThreshold = 0;
                Rift.RollingWindowMs = 6000;
                Tile.States.Clear();
                Tile.TileEffects.Clear();
            }

            public CommandResult Run(string command) => World.ExecuteText(Character.Name, command);

            public BattleState StartBattle(int monsterAtk)
            {
                Tile.Monsters.Add(new MonsterSpawn
                {
                    TemplateId = "goblin", Name = "Goblin", Hp = 1000, MaxHp = 1000,
                    Atk = monsterAtk, Def = 0, Spd = 5
                });
                var result = Run("kill");
                Assert.True(Player.BattleId != null, Text(result));
                return World.State.Battles[Player.BattleId!];
            }

            public CommandResult MonsterAttacks(BattleState battle)
            {
                Clock.Advance(1000);
                foreach (var unit in battle.Units)
                {
                    unit.NextAttackMs = unit.IsMonster ? Clock.NowMs : long.MaxValue;
                }
                return World.TickCombat();
            }

            public object? Invoke(string method, params object[] args)
            {
                var m = typeof(GameWorld).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.NotNull(m);
                return m!.Invoke(World, args);
            }
        }

        private static string Text(CommandResult result) =>
            string.Join("\n", result.Messages.Select(m => ColorMarkup.Strip(m.Text)));

        [Fact]
        public void God_player_survives_lethal_monster_damage_and_keeps_battle_and_level()
        {
            var f = new Fixture();
            Assert.True(f.Run("godmode on").Ok);
            var battle = f.StartBattle(500);
            var deaths = f.Character.Deaths;

            for (var i = 0; i < 3; i++)
            {
                var tick = f.MonsterAttacks(battle);
                var text = Text(tick);
                Assert.Contains("attacks", text);
                Assert.DoesNotContain("cc falls", text);
                Assert.Equal(0, f.Character.Deaths - deaths);
                Assert.Equal(5, f.Character.Level);
                Assert.Equal(f.Character.MaxHp + f.Character.GearHpBonus, f.Character.Hp);
                Assert.Equal(battle.Id, f.Player.BattleId);
                Assert.True(battle.FindUnit("cc")!.Hp > 0);
            }

            Assert.True(f.World.ActiveRifts.ContainsKey(f.Key));

            Assert.True(f.Run("godmode off").Ok);
            foreach (var unit in battle.Units.Where(u => u.IsMonster)) unit.Atk = 500;
            f.MonsterAttacks(battle);
            Assert.Equal(deaths + 1, f.Character.Deaths);
        }

        [Fact]
        public void God_player_survives_rift_traps_tile_effects_and_backlash()
        {
            var f = new Fixture();
            var battle = f.StartBattle(5);
            f.Run("godmode on");
            f.Character.Hp = 1;
            var result = new CommandResult();

            f.World.RecordTileDamage(result, f.Character.X, f.Character.Y, 60);
            f.Clock.Advance(f.Rift.RiftTickMs);
            f.Invoke("TickSpatialRifts", result);
            Assert.Contains("Spatial Rift tears", Text(result));
            AssertFull(f, battle);

            var backlash = new CommandResult();
            f.World.ResolveSkillCastOutcome(backlash, f.Player, "test-skill", 0,
                new[] { "evil" }, null, "", false);
            Assert.Contains("backlash", Text(backlash), StringComparison.OrdinalIgnoreCase);
            AssertFull(f, battle);

            f.Tile.States.Add(new TileStateInstance { Hazardous = true, Damage = 30 });
            var trap = new CommandResult();
            f.Invoke("TriggerStatesOnEnter", trap, f.Player, f.Character.X, f.Character.Y,
                f.Character.Facing, f.Character.X, f.Character.Y);
            Assert.Contains("30", Text(trap));
            AssertFull(f, battle);

            f.Rift.BaseOverloadThreshold = 100000;
            f.Tile.TileEffects.Add(new ActiveTileEffect
            {
                SkillId = "flame-field", Caster = "someone", ExpiresAtMs = f.Clock.NowMs + 15000,
                LastTickMs = f.Clock.NowMs - 1000
            });
            var before = f.Tile.Monsters[0].Hp;
            f.Character.Hp = 1;
            f.Invoke("TickTileEffects", new CommandResult());
            Assert.True(f.Tile.Monsters[0].Hp < before);
            AssertFull(f, battle);

            var rune = new CommandResult();
            f.Tile.TileEffects.Add(new ActiveTileEffect
            {
                SkillId = "trap-rune", Caster = "someone", ExpiresAtMs = f.Clock.NowMs + 15000
            });
            f.Character.Hp = 1;
            f.Invoke("TriggerTileEntryEffects", rune, f.Player, f.Tile);
            Assert.Contains("Trap Rune", Text(rune));
            AssertFull(f, battle);

            f.Invoke("ApplyDeath", new CommandResult(), f.Player);
            Assert.Equal(5, f.Character.Level);
            Assert.Equal(0, f.Character.Deaths);
            AssertFull(f, battle);
        }

        private static void AssertFull(Fixture f, BattleState battle)
        {
            Assert.Equal(f.Character.MaxHp + f.Character.GearHpBonus, f.Character.Hp);
            Assert.Equal(f.Character.Hp, battle.FindUnit(f.Character.Name)!.Hp);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Monster_damage_to_player_counts_toward_rift_threshold(bool god)
        {
            var f = new Fixture();
            if (god) f.Run("godmode on");
            var battle = f.StartBattle(23);

            // Only the monster attacks; the player deals no damage.
            f.MonsterAttacks(battle);
            Assert.Empty(f.World.ActiveRifts);
            Assert.Equal(1000, battle.Units.Single(u => u.IsMonster).Hp);

            var info = f.Run("riftinfo");
            Assert.True(info.Ok, Text(info));
            var match = System.Text.RegularExpressions.Regex.Match(Text(info), @"rolling damage (\d+)/(\d+)");
            Assert.True(match.Success, Text(info));
            var first = int.Parse(match.Groups[1].Value);
            Assert.True(first > 0);
            Assert.Equal(60, int.Parse(match.Groups[2].Value));
            if (!god) Assert.Equal(first, 100 - f.Character.Hp);

            for (var i = 0; i < 4 && f.World.ActiveRifts.Count == 0; i++)
            {
                f.Character.Hp = 100;
                battle.FindUnit(f.Character.Name)!.Hp = 100;
                f.MonsterAttacks(battle);
            }

            Assert.True(f.World.ActiveRifts.ContainsKey(f.Key));
            Assert.Contains("size 1, radius 0", Text(f.Run("riftinfo")));

            f.World.RecordTileDamage(new CommandResult(), f.Character.X, f.Character.Y, 60);
            Assert.Contains("size 2, radius 1", Text(f.Run("riftinfo")));
        }

        [Fact]
        public void Player_damage_to_monster_counts_and_expired_damage_leaves_the_window()
        {
            var f = new Fixture();
            var battle = f.StartBattle(5);
            f.Clock.Advance(1000);
            foreach (var unit in battle.Units)
                unit.NextAttackMs = unit.IsMonster ? long.MaxValue : f.Clock.NowMs;
            f.World.TickCombat();

            var monster = battle.Units.Single(u => u.IsMonster);
            var dealt = 1000 - monster.Hp;
            Assert.True(dealt > 0);
            Assert.Contains($"rolling damage {dealt}/60", Text(f.Run("riftinfo")));

            f.Clock.Advance(6001);
            Assert.Contains("rolling damage 0/60", Text(f.Run("riftinfo")));
        }

        [Theory]
        [InlineData("godmode")]
        [InlineData("godmode on")]
        [InlineData("godmode off")]
        [InlineData("godmode status")]
        [InlineData("riftinfo")]
        public void Non_admins_are_refused(string command)
        {
            var f = new Fixture(admin: false);
            var result = f.Run(command);
            Assert.False(result.Ok);
            Assert.Contains(Loc.T("en", "error.notAdmin"), Text(result));
            Assert.DoesNotContain("(God)", f.World.FormatPrompt(f.Character.Name));

            var battle = f.StartBattle(500);
            f.MonsterAttacks(battle);
            Assert.Equal(1, f.Character.Deaths);
        }

        [Theory]
        [InlineData("en", "(God)")]
        [InlineData("zh-TW", "(無敵)")]
        public void Godmode_toggles_and_shows_localized_coloured_tags(string lang, string tag)
        {
            var f = new Fixture();
            f.Character.Lang = lang;

            Assert.Contains(Loc.T(lang, "debug.god.on"), Text(f.Run("godmode")));
            Assert.Contains(f.Character.Name + " ", f.World.FormatPrompt(f.Character.Name));
            Assert.Contains("\u001b[", f.World.FormatPrompt(f.Character.Name));
            var plainPrompt = System.Text.RegularExpressions.Regex.Replace(
                f.World.FormatPrompt(f.Character.Name), @"\x1b\[[0-9;]*m", "");
            Assert.Contains("cc " + tag + " ", plainPrompt);

            var score = f.Run("score");
            Assert.Contains(ColorMarkup.Wrap("anomalySkill", tag), score.Messages.Single(m => m.Text.Contains(tag)).Text);

            Assert.Contains(Loc.T(lang, "debug.god.on"), Text(f.Run("godmode status")));
            Assert.Contains(Loc.T(lang, "debug.god.on"), Text(f.Run("godmode on")));
            Assert.Contains(Loc.T(lang, "debug.god.off"), Text(f.Run("godmode off")));
            Assert.DoesNotContain(tag, Text(f.Run("score")));
            Assert.DoesNotContain(tag, f.World.FormatPrompt(f.Character.Name));
            Assert.Contains(Loc.T(lang, "debug.god.on"), Text(f.Run("godmode")));
            Assert.Contains(Loc.T(lang, "debug.god.off"), Text(f.Run("godmode")));

            f.Character.Lang = "zh-TW";
            Assert.Matches("[\\u4e00-\\u9fff]", Text(f.Run("riftinfo")));
        }

        [Fact]
        public void God_player_leaving_a_battle_does_not_die()
        {
            var f = new Fixture();
            f.Run("godmode on");
            f.StartBattle(500);
            f.World.Leave(f.Character.Name);

            Assert.Equal(0, f.Character.Deaths);
            Assert.Equal(5, f.Character.Level);
            Assert.Equal(100, f.Character.Hp);
            Assert.Empty(f.World.State.Battles);
        }
    }
}
