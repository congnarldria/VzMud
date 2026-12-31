using Game.Core;

namespace Game.Tests;

public class BattleAndLootTests
{
    [Fact]
    public void Room_combat_engages_without_board_range_checks()
    {
        var a = Character.CreateNew("Ann");
        var goblin = MonsterCatalog.Goblin(1);
        var battle = BattleEngine.CreatePartyVsMonsters(new[] { a }, new[] { goblin }, 3, 1, 1);
        var unit = battle.FindUnit("Ann")!;
        var foe = battle.Units.First(u => u.IsMonster);

        var hit = BattleEngine.ResolveAttack(battle, unit, foe, "en");
        Assert.Contains("attacks", hit);
        Assert.True(foe.Hp < foe.MaxHp);
        Assert.Equal(BattlePhase.Fighting, battle.Phase);
    }

    [Fact]
    public void Battle_targets_accept_prefix_and_index()
    {
        var a = Character.CreateNew("Ann");
        var battle = BattleEngine.CreatePartyVsMonsters(
            new[] { a },
            new[] { MonsterCatalog.Goblin(1), MonsterCatalog.Goblin(1) },
            3, 1, 1);
        var unit = battle.FindUnit("Ann")!;
        string error;
        var first = BattleEngine.FindTarget(battle, unit, "g", null, null, "en", out error);
        var second = BattleEngine.FindTarget(battle, unit, "GOBLIN 2", null, null, "en", out error);
        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.NotEqual(first!.Id, second!.Id);

        var missing = BattleEngine.FindTarget(battle, unit, "g 3", null, null, "en", out error);
        Assert.Null(missing);
        Assert.Contains("g 3", error);
    }

    [Fact]
    public void Heartbeat_resolves_attacks_without_further_commands()
    {
        var clock = new ManualGameClock();
        var world = new GameWorld(7, clock, 1000);
        world.Join(Character.CreateNew("Ann"));
        world.ExecuteText("Ann", "enter");
        world.ExecuteText("Ann", "e");
        var room = world.ExecuteText("Ann", "e");
        Assert.DoesNotContain(room.Messages, m => m.Text.Contains("fight begins") || m.Text.Contains("Combat begins"));
        Assert.Contains(room.Messages, m => m.Text.Contains("Goblin"));
        Assert.Null(world.GetPlayer("Ann")!.BattleId);

        var encounter = world.ExecuteText("Ann", "kill g");
        Assert.Contains(encounter.Messages, m => m.Text.Contains("Combat begins") || m.Text.Contains("[Combat]"));

        var before = world.TickCombat();
        Assert.DoesNotContain(before.Messages, m => m.Text.Contains("attacks"));

        clock.Advance(1000);
        var round = world.TickCombat();
        Assert.Contains(round.Messages, m => m.Text.Contains("attacks"));
        Assert.NotNull(world.GetPlayer("Ann")!.BattleId);
    }

    [Fact]
    public void Commands_work_during_realtime_combat()
    {
        var clock = new ManualGameClock();
        var world = new GameWorld(8, clock, 1000);
        world.Join(Character.CreateNew("Ann"));
        world.ExecuteText("Ann", "enter");
        world.ExecuteText("Ann", "e");
        world.ExecuteText("Ann", "e");
        world.ExecuteText("Ann", "kill g");

        var say = world.ExecuteText("Ann", "say hold");
        Assert.Contains(say.Messages, m => m.Text.Contains("hold"));

        var look = world.ExecuteText("Ann", "look");
        Assert.Contains(look.Messages, m => m.Text.Contains("[Combat]"));

        var potion = world.ExecuteText("Ann", "use potion");
        Assert.Contains(potion.Messages, m => m.Text.Contains("drink") || m.Text.Contains("HP"));

        var move = world.ExecuteText("Ann", "w");
        Assert.Contains(move.Messages, m => m.Text.Contains("flee"));
        Assert.NotNull(world.GetPlayer("Ann")!.BattleId);
    }

    [Fact]
    public void Full_battle_can_be_won_and_drops_loot()
    {
        var clock = new ManualGameClock();
        var world = new GameWorld(7, clock, 1000);
        world.Join(Character.CreateNew("甲"));
        world.Join(Character.CreateNew("乙"));
        world.ExecuteText("甲", "invite 乙");
        world.ExecuteText("乙", "accept");
        world.ExecuteText("甲", "enter");
        world.ExecuteText("甲", "e");
        var room = world.ExecuteText("甲", "e");
        Assert.Null(world.GetPlayer("甲")!.BattleId);
        Assert.Contains(room.Messages, m => m.Text.Contains("Goblin") || m.Text.Contains("哥布林"));
        var encounter = world.ExecuteText("甲", "kill g");
        Assert.Contains(encounter.Messages, m => m.Text.Contains("Combat begins") || m.Text.Contains("[Combat]"));
        Assert.NotNull(world.GetPlayer("乙")!.BattleId);

        world.ExecuteText("甲", "auto");
        world.ExecuteText("乙", "auto");
        var won = false;
        for (var i = 0; i < 40; i++)
        {
            clock.Advance(1000);
            world.TickAuto();
            var tick = world.TickCombat();
            if (tick.Messages.Any(m => m.Text.Contains("Victory")))
            {
                won = true;
                break;
            }
        }

        Assert.True(won);
        Assert.Null(world.GetPlayer("甲")!.BattleId);
        var look = world.ExecuteText("甲", "look");
        Assert.Contains(look.Messages, m => m.Text.Contains("corpse") || m.Text.Contains("Corpse"));
        Assert.DoesNotContain(look.Messages, m => m.Text.Contains("chance") || m.Text.Contains("0.55"));
        var loot = world.ExecuteText("甲", "get all");
        Assert.Contains(loot.Messages, m => m.Text.Contains("pick up") || m.Text.Contains("gold") || m.Text.Contains("nothing"));
    }

    [Fact]
    public void Flee_can_fail_or_succeed_and_uses_a_cooldown()
    {
        var clock = new ManualGameClock();
        var world = new GameWorld(21, clock, 1000);
        world.Join(Character.CreateNew("Ann"));
        world.ExecuteText("Ann", "enter");
        world.ExecuteText("Ann", "e");
        world.ExecuteText("Ann", "e");
        world.ExecuteText("Ann", "kill g");
        Assert.NotNull(world.GetPlayer("Ann")!.BattleId);

        var first = world.ExecuteText("Ann", "flee");
        Assert.Contains(first.Messages, m => m.Text.Contains("flee") || m.Text.Contains("escape") || m.Text.Contains("break away"));

        if (world.GetPlayer("Ann")!.BattleId != null)
        {
            var wait = world.ExecuteText("Ann", "flee");
            Assert.Contains(wait.Messages, m => m.Text.Contains("moment") || m.Text.Contains("wait"));
        }

        var escaped = world.GetPlayer("Ann")!.BattleId == null;
        for (var i = 0; i < 12 && !escaped; i++)
        {
            clock.Advance(4000);
            var again = world.ExecuteText("Ann", "escape");
            escaped = world.GetPlayer("Ann")!.BattleId == null;
            if (!escaped)
            {
                Assert.Contains(again.Messages, m => m.Text.Contains("fails") || m.Text.Contains("flee"));
            }
        }

        Assert.True(escaped);
    }

    [Fact]
    public void Arena_pk_uses_the_realtime_engine()
    {
        var clock = new ManualGameClock();
        var world = new GameWorld(15, clock, 1000);
        world.Join(Character.CreateNew("Ann"));
        world.Join(Character.CreateNew("Bob"));
        world.ExecuteText("Ann", "s");
        world.ExecuteText("Bob", "s");
        var start = world.ExecuteText("Ann", "challenge bob");
        Assert.Contains(start.Messages, m => m.Text.Contains("Arena") || m.Text.Contains("[Combat]"));
        Assert.NotNull(world.GetPlayer("Ann")!.BattleId);
        Assert.NotNull(world.GetPlayer("Bob")!.BattleId);

        var finished = false;
        for (var i = 0; i < 40; i++)
        {
            clock.Advance(1000);
            var tick = world.TickCombat();
            if (tick.Messages.Any(m => m.Text.Contains("wins")))
            {
                finished = true;
                break;
            }
        }

        Assert.True(finished);
        Assert.Null(world.GetPlayer("Ann")!.BattleId);
        Assert.Null(world.GetPlayer("Bob")!.BattleId);
    }

    [Fact]
    public void Loot_stats_are_capped_by_depth()
    {
        var rng = new Random(99);
        for (var i = 0; i < 40; i++)
        {
            var item = LootGenerator.RollEquipment(rng, 1);
            LootGenerator.ClampToDepth(item);
            Assert.True(item.AtkBonus <= LootGenerator.AttackCap(1));
            Assert.True(item.DefBonus <= LootGenerator.DefenseCap(1));
        }

        var cheat = new Item { Kind = ItemKind.Weapon, AtkBonus = 999, Depth = 1 };
        LootGenerator.ClampToDepth(cheat);
        Assert.Equal(LootGenerator.AttackCap(1), cheat.AtkBonus);
    }

    [Fact]
    public void Walking_into_a_monster_room_does_not_start_combat()
    {
        var world = new GameWorld(31);
        world.Join(Character.CreateNew("Ann"));
        world.ExecuteText("Ann", "enter");
        world.ExecuteText("Ann", "e");
        var room = world.ExecuteText("Ann", "e");
        Assert.Null(world.GetPlayer("Ann")!.BattleId);
        Assert.DoesNotContain(room.Messages, m => m.Text.Contains("fight begins") || m.Text.Contains("Combat begins"));
        Assert.Contains(room.Messages, m => m.Text.Contains("Monsters:") && m.Text.Contains("Goblin"));

        var started = world.ExecuteText("Ann", "hit goblin");
        Assert.NotNull(world.GetPlayer("Ann")!.BattleId);
        Assert.Contains(started.Messages, m => m.Text.Contains("Combat begins") || m.Text.Contains("[Combat]"));
    }

    [Fact]
    public void Aggro_switch_starts_combat_when_entering_a_monster_room()
    {
        var world = new GameWorld(32, aggro: true);
        world.Join(Character.CreateNew("Ann"));
        world.ExecuteText("Ann", "enter");
        world.ExecuteText("Ann", "e");
        var encounter = world.ExecuteText("Ann", "e");
        Assert.NotNull(world.GetPlayer("Ann")!.BattleId);
        Assert.Contains(encounter.Messages, m => m.Text.Contains("Combat begins") || m.Text.Contains("[Combat]"));
    }

    [Fact]
    public void Default_map_start_can_reach_exit_and_first_goblin()
    {
        var map = DungeonMap.CreateDefault();
        Assert.True(map.CanReach(map.StartX, map.StartY, 3, 1));
        Assert.True(map[3, 1].HasMonsters);
        Assert.True(map.CanReach(map.StartX, map.StartY, 14, 11));
    }
}
