using System.Reflection;
using System.Text.RegularExpressions;
using Game.Core;
using Game.Server;
using Xunit.Abstractions;

namespace Game.Tests;

public sealed class RiftAccountingTests : IDisposable
{
    private readonly ClassCatalog _previous = ClassCatalogLive.Current;
    private readonly ManualGameClock _clock = new ManualGameClock();
    private readonly GameWorld _world;
    private readonly Character _cc;
    private readonly ITestOutputHelper _out;

    public RiftAccountingTests(ITestOutputHelper output)
    {
        _out = output;
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "content", "world.json")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        _world = new GameWorld(1234, _clock);
        Assert.Null(_world.ApplyContent(new ContentFolderStore(Path.Combine(dir!.FullName, "content")).Load()));
        _cc = Character.CreateNew("cc");
        _cc.Lang = "en";
        _world.Admins.Add(_cc.Name);
        _world.Join(_cc);
        _cc.TownRoom = TownRoom.Tavern; Run("look");
        Assert.Equal(TownRoom.Tavern, _cc.TownRoom);
        Assert.True(Run("godmode on").Ok);
    }

    public void Dispose() => ClassCatalogLive.Set(_previous);

    private CommandResult Run(string c) => _world.ExecuteText(_cc.Name, c);
    private static string Text(CommandResult r) => string.Join("\n", r.Messages.Select(m => ColorMarkup.Strip(m.Text)));
    private SpatialRiftConfig Config => _world.Content.World!.SpatialRift;

    private BattleState StartBarkeep()
    {
        var result = Run("kill barkeep");
        var id = _world.GetPlayer(_cc.Name)!.BattleId;
        Assert.True(id != null, Text(result));
        return _world.State.Battles[id!];
    }

    private sealed record Contributor(object Source, long AtMs, int Damage);

    private List<Contributor> Contributors()
    {
        var rooms = (System.Collections.IDictionary)typeof(GameWorld)
            .GetField("_townRiftRooms", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_world)!;
        var room = rooms[TownRoom.Tavern];
        if (room == null) return new List<Contributor>();
        var list = (System.Collections.IEnumerable)room.GetType()
            .GetField("Contributors", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!.GetValue(room)!;
        var result = new List<Contributor>();
        foreach (var c in list)
        {
            var t = c.GetType();
            result.Add(new Contributor(c, (long)t.GetField("AtMs")!.GetValue(c)!, (int)t.GetField("Damage")!.GetValue(c)!));
        }
        return result;
    }

    private List<Contributor> CopyNewContributors(Func<CommandResult> action, out CommandResult result)
    {
        var before = new HashSet<object>(Contributors().Select(c => c.Source), ReferenceEqualityComparer.Instance);
        result = action();
        return Contributors().Where(c => !before.Contains(c.Source)).ToList();
    }

    [Theory]
    [InlineData("en")]
    [InlineData("zh-TW")]
    public void God_mode_cc_attacking_tavern_barkeep_sees_the_same_damage_that_feeds_rifts(string lang)
    {
        _cc.Lang = lang;
        // cc has about 30 HP, which previously hid the barkeep's much larger hit.
        Assert.InRange(_cc.Hp, 30, 39);
        var battle = StartBarkeep();
        var hits = new List<(long Time, int Damage)>();

        for (var elapsed = 250; elapsed <= 6000; elapsed += 250)
        {
            _clock.Advance(250);
            battle.Units.Single(u => !u.IsMonster).NextAttackMs = long.MaxValue;
            var added = CopyNewContributors(() => _world.TickCombat(), out var result);
            var text = Text(result);
            var pattern = lang == "en"
                ? @"Barkeep\(barkeep\) attacks cc for (\d+) damage\."
                : @"攻擊 cc，造成 (\d+) 傷害。";
            var matches = Regex.Matches(text, pattern);
            var displayed = matches.Sum(m => long.Parse(m.Groups[1].Value));
            Assert.Equal(displayed, added.Sum(c => (long)c.Damage));
            foreach (Match m in matches)
            {
                var barkeep = battle.Units.Single(u => u.IsMonster);
                var player = battle.Units.Single(u => !u.IsMonster);
                var damage = int.Parse(m.Groups[1].Value);
                var baseDamage = Math.Max(1, barkeep.Atk - player.Def);
                Assert.True(damage == baseDamage || damage == baseDamage + Math.Max(1, Math.Min(player.MaxHp, baseDamage) / 2),
                    $"Unexpected damage {damage}; base {baseDamage}.\n{text}");
                Assert.True(damage > 1000);
                hits.Add((elapsed, damage));
                _out.WriteLine($"{elapsed} ms: {text.Split('\n').First(l => l.Contains(m.Value))}; recorded {added.Sum(c => c.Damage)}");
            }

            Assert.Equal(_cc.MaxHp + _cc.GearHpBonus, _cc.Hp);
            if (hits.Count == 1 && hits.Sum(h => h.Damage) < 2000)
                Assert.Null(_world.GetTownRift(TownRoom.Tavern));
            if (hits.Sum(h => h.Damage) >= 2000)
                Assert.NotNull(_world.GetTownRift(TownRoom.Tavern));

            var repeated = CopyNewContributors(() => _world.TickCombat(), out _);
            Assert.Empty(repeated);
        }

        Assert.NotEmpty(hits);
        _out.WriteLine($"Barkeep hits in 6 s: {hits.Count}; total {hits.Sum(h => h.Damage)}");
        Assert.Equal(0, _cc.Deaths);
    }

    [Fact]
    public void Both_sides_of_a_god_mode_fight_are_recorded_once_at_the_displayed_damage()
    {
        Config.BaseOverloadThreshold = 100000;
        _cc.Level = 90;
        _cc.BaseAtk = 200;
        var battle = StartBarkeep();
        var attacks = 0;
        for (var i = 0; i < 24; i++)
        {
            _clock.Advance(250);
            var added = CopyNewContributors(() => _world.TickCombat(), out var result);
            if (_world.GetPlayer(_cc.Name)!.BattleId == null) break;
            var messages = result.Messages.Select(m => ColorMarkup.Strip(m.Text))
                .Select(t => Regex.Match(t, @" attacks .+? for (\d+) damage\."))
                .Where(m => m.Success).ToList();
            attacks += messages.Count;
            Assert.Equal(messages.Sum(m => long.Parse(m.Groups[1].Value)), added.Sum(c => (long)c.Damage));
        }
        Assert.True(attacks >= 4);
    }

    [Fact]
    public void Actual_thirty_damage_barkeep_hits_against_god_mode_cc_do_not_open_a_rift()
    {
        var battle = StartBarkeep();
        var barkeep = battle.Units.Single(u => u.IsMonster);
        // Control the incoming attack to model a genuinely small hit without changing the NPC's default strength.
        barkeep.ConcealedNpc = false;
        barkeep.Atk = 33;
        barkeep.Enchantments?.Clear();
        barkeep.WeaponSockets?.Clear();
        barkeep.Skills?.Clear();
        barkeep.Statuses?.Clear();
        _cc.BaseDef = 3;

        var history = new List<(long Time, int Damage)>();
        for (var elapsed = 250; elapsed <= 18000; elapsed += 250)
        {
            _clock.Advance(250);
            battle.Units.Single(u => !u.IsMonster).NextAttackMs = long.MaxValue;
            var added = CopyNewContributors(() => _world.TickCombat(), out var result);
            var match = Regex.Match(Text(result), @"attacks cc for (\d+) damage\.");
            if (match.Success)
            {
                var damage = int.Parse(match.Groups[1].Value);
                Assert.InRange(damage, 30, 45);
                // Critical hits record the base hit and the critical bonus separately.
                Assert.InRange(added.Count, 1, 2);
                Assert.Equal(damage, added.Sum(c => c.Damage));
                if (added.Count == 2)
                    Assert.Contains(Loc.T("en", "battle.crit"), ColorMarkup.Strip(Text(result)));
                history.Add((_clock.NowMs, damage));
            }
            else
            {
                Assert.Empty(added);
            }

            var expected = history.Where(h => h.Time >= _clock.NowMs - 6000).Sum(h => h.Damage);
            var info = Text(Run("riftinfo"));
            Assert.Contains($"{expected}/2000", info);
            Assert.Null(_world.GetTownRift(TownRoom.Tavern));
        }
        Assert.True(history.Count >= 8);
    }

    [Theory]
    [InlineData(true, 4000)]
    [InlineData(false, 4000)]
    [InlineData(true, 3000)]
    [InlineData(false, 5000)]
    [InlineData(true, 250)]
    public void Rift_damage_uses_configured_interval_and_is_slower_than_normal_attacks(bool town, int configured)
    {
        Assert.Equal(4000, Config.RiftTickMs);
        Assert.Equal(4000, new SpatialRiftConfig().RiftTickMs);
        Config.RiftTickMs = configured;
        Config.BaseDurationMs = 15000;

        if (!town)
        {
            Run("s");
            Run("enter");
            Assert.Equal(AreaKind.Dungeon, _cc.Area);
            var tile = _world.Map[_cc.X, _cc.Y];
            tile.Monsters.Clear();
            tile.Npcs.Clear();
            tile.States.Clear();
            tile.TileEffects.Clear();
            _world.RecordTileDamage(new CommandResult(), _cc.X, _cc.Y, 2000);
            Assert.NotEmpty(_world.ActiveRifts);
        }
        else
        {
            _world.RecordTownDamage(new CommandResult(), TownRoom.Tavern, 2000);
            Assert.NotNull(_world.GetTownRift(TownRoom.Tavern));
        }

        var expectedInterval = Math.Max(configured, _world.CombatIntervalMs + 250);
        Assert.True(expectedInterval > _world.CombatIntervalMs);
        var times = new List<int>();
        for (var elapsed = 0; elapsed <= 15000; elapsed += 250)
        {
            if (elapsed > 0) _clock.Advance(250);
            var result = _world.TickCombat();
            var messages = result.Messages.Where(m => ColorMarkup.Strip(m.Text).Contains("Spatial Rift tears")).ToList();
            Assert.True(messages.Count <= 1);
            if (messages.Count == 1)
            {
                times.Add(elapsed);
                var damage = Math.Max(1, (int)Math.Round(_cc.MaxHp * Config.BaseMaxHpDamageFraction));
                Assert.Contains($"for {damage} damage", ColorMarkup.Strip(messages[0].Text));
            }
        }

        var expected = new List<int>();
        var next = expectedInterval;
        while (true)
        {
            var polled = ((next + 249) / 250) * 250;
            if (polled >= 15000) break;
            expected.Add(polled);
            next = polled + expectedInterval;
        }
        Assert.Equal(expected, times);
        if (town) Assert.Null(_world.GetTownRift(TownRoom.Tavern));
        else Assert.Empty(_world.ActiveRifts);
    }

    [Fact]
    public void Overlapping_dungeon_rifts_do_not_make_rift_damage_more_frequent()
    {
        Run("s");
        Run("enter");
        var tile = _world.Map[_cc.X, _cc.Y];
        tile.Monsters.Clear();
        tile.Npcs.Clear();
        tile.States.Clear();
        tile.TileEffects.Clear();

        // Enlarged rifts reach the player from an adjacent tile.
        var adjacentX = _cc.X + 1 < _world.Map.Width ? _cc.X + 1 : _cc.X - 1;
        _world.RecordTileDamage(new CommandResult(), _cc.X, _cc.Y, 2000);
        _clock.Advance(1000);
        _world.RecordTileDamage(new CommandResult(), adjacentX, _cc.Y, 2000);
        _world.RecordTileDamage(new CommandResult(), adjacentX, _cc.Y, 2000);

        var times = new List<long>();
        for (var elapsed = 1250; elapsed <= 12000; elapsed += 250)
        {
            _clock.Advance(250);
            var result = _world.TickCombat();
            if (Text(result).Contains("Spatial Rift tears")) times.Add(elapsed);
        }
        Assert.NotEmpty(times);
        for (var i = 1; i < times.Count; i++)
            Assert.True(times[i] - times[i - 1] >= 4000);
    }
}
