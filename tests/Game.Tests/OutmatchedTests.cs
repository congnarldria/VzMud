using System.Reflection;
using Game.Core;
using Game.Server;

namespace Game.Tests;

public sealed class OutmatchedTests : IDisposable
{
    private readonly ClassCatalog _previous = ClassCatalogLive.Current;
    private readonly ManualGameClock _clock = new ManualGameClock();
    private readonly GameWorld _world;
    private readonly Character _player;

    public OutmatchedTests()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "content", "world.json")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        _world = new GameWorld(2027, _clock);
        Assert.Null(_world.ApplyContent(new ContentFolderStore(Path.Combine(dir!.FullName, "content")).Load()));
        _player = Character.CreateNew("cc");
        _world.Admins.Add(_player.Name);
        _world.Join(_player);
        _player.TownRoom = TownRoom.Tavern; Run("look");
        Assert.Equal(TownRoom.Tavern, _player.TownRoom);
        Assert.True(Run("godmode on").Ok);
    }

    public void Dispose() => ClassCatalogLive.Set(_previous);
    private CommandResult Run(string c) => _world.ExecuteText(_player.Name, c);
    private static string Text(CommandResult r) => string.Join("\n", r.Messages.Select(m => ColorMarkup.Strip(m.Text)));

    private object? Invoke(string method, params object[] args)
    {
        var m = typeof(GameWorld).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(m);
        return m!.Invoke(_world, args);
    }

    private BattleState Start(string command)
    {
        var r = Run(command);
        var id = _world.GetPlayer(_player.Name)!.BattleId;
        Assert.True(id != null, Text(r));
        return _world.State.Battles[id!];
    }

    private string PlayerAttack(BattleState battle)
    {
        _clock.Advance(_world.CombatIntervalMs);
        var me = battle.Units.Single(u => !u.IsMonster);
        var foe = battle.Units.First(u => u.IsMonster);
        foreach (var u in battle.Units) u.NextAttackMs = u == me ? _clock.NowMs : long.MaxValue;
        me.TargetId = foe.Id;
        return Text(_world.TickCombat());
    }

    private void RaiseTo90()
    {
        var p = _world.GetPlayer(_player.Name)!;
        for (var level = 2; level <= 90; level++)
        {
            _player.Level = level;
            Invoke("ApplyLevelGrowth", new CommandResult(), p);
        }
    }

    [Theory]
    [InlineData("en", "doesn't even scratch")]
    [InlineData("zh-TW", "你的攻擊對")]
    public void Level_one_player_cannot_hurt_the_barkeep(string lang, string expected)
    {
        _player.Lang = lang;
        Assert.Equal(1, _player.Level);
        var battle = Start("kill barkeep");
        var me = battle.Units.Single(u => !u.IsMonster);
        var foe = battle.Units.Single(u => u.IsMonster);
        Assert.Equal(90, foe.Level);
        Assert.Equal(90, foe.Power);

        // Critical hits, enchantments, and triggered skills must not bypass the rule.
        _player.Luk = 400;
        me.Enchantments = new List<AppliedEnchantment> { new AppliedEnchantment { Id = "flaming", Power = 5 } };
        me.Skills = new List<string> { "grand-unifying-slap", "banana-peel-paradox", "universe-class-sneeze" };
        var hp = foe.Hp;
        for (var i = 0; i < 12; i++)
        {
            var text = PlayerAttack(battle);
            Assert.Contains(expected, text);
            Assert.Contains("barkeep", text);
            Assert.DoesNotContain("CRIT", text);
            Assert.Equal(hp, foe.Hp);
        }

        _player.Lang = "en";
        Assert.Contains("rolling damage 0/2000", Text(Run("riftinfo")));
        Assert.Null(_world.GetTownRift(TownRoom.Tavern));

        var cast = Text(Run("cast weaken barkeep"));
        Assert.Contains("doesn't even scratch", cast);
        Assert.DoesNotContain(foe.Statuses, s => s.Id == "weaken");
    }

    [Fact]
    public void Level_ninety_player_damages_the_barkeep()
    {
        RaiseTo90();
        Assert.Equal(90, _player.Level);
        var battle = Start("kill barkeep");
        var foe = battle.Units.Single(u => u.IsMonster);
        var hp = foe.Hp;
        var text = PlayerAttack(battle);
        Assert.True(foe.Hp < hp, text);
        Assert.DoesNotContain("doesn't even scratch", text);
        Assert.DoesNotContain("rolling damage 0/2000", Text(Run("riftinfo")));
    }

    [Theory]
    [InlineData("goblin", 1)]
    [InlineData("slime", 3)]
    [InlineData("skeleton", 3)]
    public void Normal_low_level_fights_keep_their_usual_damage(string monster, int defense)
    {
        var battle = BattleEngine.CreatePartyVsMonsters(
            new[] { Character.CreateNew("Ann") },
            new[] { new MonsterSpawn { TemplateId = monster, Name = monster, Hp = 100, MaxHp = 100, Atk = 5, Def = defense } },
            1, 1, 1);
        var player = battle.Units.Single(u => !u.IsMonster);
        var foe = battle.Units.Single(u => u.IsMonster);

        var expected = Math.Max(1, player.Atk - foe.Def);
        BattleEngine.ResolveAttack(battle, player, foe, "en");
        Assert.Equal(100 - expected, foe.Hp);

        // A slightly higher defense still allows the normal minimum of one damage.
        foe.Def = player.Atk + 2;
        var before = foe.Hp;
        BattleEngine.ResolveAttack(battle, player, foe, "en");
        Assert.Equal(before - 1, foe.Hp);

        Assert.True(Run("spawn " + monster + " 1").Ok);
        var live = Start("kill " + monster);
        var target = live.Units.Single(u => u.IsMonster);
        target.Hp = target.MaxHp = 100;
        var text = PlayerAttack(live);
        Assert.True(target.Hp < 100, text);
        Assert.DoesNotContain("doesn't even scratch", text);
    }

    [Fact]
    public void Monsters_and_arena_players_follow_the_same_configurable_rule()
    {
        Assert.True(Run("spawn skeleton 90").Ok);
        var battle = Start("kill skeleton");
        var skeleton = battle.Units.Single(u => u.IsMonster);
        var me = battle.Units.Single(u => !u.IsMonster);

        // Make the skeleton weak in level and the player extremely high level.
        skeleton.Level = 1;
        _player.Level = 90;
        _player.BaseDef = 3;
        var hp = _player.Hp;
        _clock.Advance(_world.CombatIntervalMs);
        skeleton.NextAttackMs = _clock.NowMs;
        me.NextAttackMs = long.MaxValue;
        var text = Text(_world.TickCombat());
        Assert.Contains("doesn't even scratch you", text);
        Assert.Equal(hp, _player.Hp);
        Assert.Contains("rolling damage 0/2000", Text(Run("riftinfo")));

        var a = Character.CreateNew("Low");
        var b = Character.CreateNew("High");
        b.Level = 60;
        var arena = BattleEngine.CreateArena(new[] { a }, new[] { b });
        var low = arena.FindUnit("Low")!;
        var high = arena.FindUnit("High")!;
        var highHp = high.Hp;
        low.Atk = 500;
        BattleEngine.ResolveAttack(arena, low, high, "en");
        Assert.Equal(highHp, high.Hp);

        arena.Outmatched = new OutmatchedConfig { Enabled = false };
        BattleEngine.ResolveAttack(arena, low, high, "en");
        Assert.True(high.Hp < highHp);

        arena.Outmatched = new OutmatchedConfig { LevelDifference = 100, PowerRatio = 3 };
        highHp = high.Hp;
        BattleEngine.ResolveAttack(arena, low, high, "en");
        Assert.Equal(highHp, high.Hp);
    }

    [Fact]
    public void Spatial_effects_and_rifts_respect_the_strength_of_their_source()
    {
        Run("s");
        Run("enter");
        Assert.Equal(AreaKind.Dungeon, _player.Area);
        var tile = _world.Map[_player.X, _player.Y];
        tile.Monsters.Clear();
        tile.Npcs.Clear();
        tile.States.Clear();
        tile.TileEffects.Clear();

        var master = _world.Content.Spawn(new NpcPlacement { TemplateId = "barkeep" }, 1);
        var goblin = MonsterCatalog.Goblin(1);
        goblin.Hp = goblin.MaxHp = 100;
        tile.Monsters.Add(master);
        tile.Monsters.Add(goblin);
        var masterHp = master.Hp;

        tile.TileEffects.Add(new ActiveTileEffect
        {
            SkillId = "flame-field", Caster = _player.Name,
            ExpiresAtMs = _clock.NowMs + 15000, LastTickMs = _clock.NowMs - 1000
        });
        Invoke("TickTileEffects", new CommandResult());
        Assert.Equal(masterHp, master.Hp);
        Assert.Equal(96, goblin.Hp);

        tile.TileEffects.Clear();
        Invoke("RecordEnvironmentDamage", new CommandResult(), _player.X, _player.Y, 2000, _player.Name);
        Assert.NotEmpty(_world.ActiveRifts);
        _clock.Advance(4000);
        Invoke("TickSpatialRifts", new CommandResult());
        Assert.Equal(masterHp, master.Hp);
        Assert.True(goblin.Hp < 96);
    }

    [Fact]
    public void All_strong_town_npcs_are_configured_as_masters()
    {
        foreach (var pack in new[] { _world.Content, ContentPack.CreateBuiltIn() })
        {
            var masters = pack.Templates.Where(t => t.Provokable).ToList();
            Assert.Equal(15, masters.Count);
            Assert.All(masters, t =>
            {
                Assert.True(t.Level >= 90);
                Assert.True(t.Power >= 90);
                Assert.True(t.Def >= 90);
            });
        }
    }
}
