using Game.Core;

namespace Game.Tests;

public class BattleAndLootTests
{
    [Fact]
    public void Battle_move_then_attack_is_validated()
    {
        var a = Character.CreateNew("甲");
        var goblin = MonsterCatalog.Goblin(1);
        var battle = BattleEngine.CreatePartyVsMonsters(new[] { a }, new[] { goblin }, 3, 1, 1);
        var unit = battle.FindUnit("甲")!;
        var foe = battle.Units.First(u => u.IsMonster);

        var far = BattleEngine.TryAttack(battle, unit, foe);
        Assert.Contains("range", far);

        var tooFar = BattleEngine.TryMove(battle, unit, 5, 0);
        Assert.Contains("Out of move range", tooFar);

        var moved = BattleEngine.TryMove(battle, unit, 2, 1);
        Assert.Contains("moves", moved);
        Assert.Equal(2, unit.X);

        var again = BattleEngine.TryMove(battle, unit, 3, 1);
        Assert.Contains("already moved", again);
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
    public void Full_battle_can_be_won_and_drops_loot()
    {
        var world = new GameWorld(7);
        world.Join(Character.CreateNew("甲"));
        world.Join(Character.CreateNew("乙"));
        world.ExecuteText("甲", "邀請 乙");
        world.ExecuteText("乙", "接受");
        world.ExecuteText("甲", "進入地城");
        world.ExecuteText("甲", "東");
        var encounter = world.ExecuteText("甲", "東");
        Assert.Contains(encounter.Messages, m => m.Text.Contains("fight begins") || m.Text.Contains("Tactics"));

        world.ExecuteText("甲", "自動");
        world.ExecuteText("乙", "自動");
        var won = false;
        for (var i = 0; i < 40; i++)
        {
            var tick = world.TickAuto();
            if (tick.Messages.Any(m => m.Text.Contains("Victory")))
            {
                won = true;
                break;
            }
        }

        Assert.True(won);
        Assert.Null(world.GetPlayer("甲")!.BattleId);
        var loot = world.ExecuteText("甲", "撿起");
        Assert.Contains(loot.Messages, m => m.Text.Contains("pick up") || m.Text.Contains("gold"));
        Assert.True(world.GetPlayer("甲")!.Character.Gold > 30 || world.GetPlayer("甲")!.Character.Inventory.Count > 3);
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
    public void Default_map_start_can_reach_exit_and_first_goblin()
    {
        var map = DungeonMap.CreateDefault();
        Assert.True(map.CanReach(map.StartX, map.StartY, 3, 1));
        Assert.True(map[3, 1].HasMonsters);
        Assert.True(map.CanReach(map.StartX, map.StartY, 14, 11));
    }
}
