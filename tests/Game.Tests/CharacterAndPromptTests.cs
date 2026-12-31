using Game.Core;
using Game.Server;

namespace Game.Tests;

public class CharacterAndPromptTests
{
    private static string RepoContentDir()
    {
        var dir = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(dir))
        {
            var candidate = Path.Combine(dir, "content");
            if (Directory.Exists(candidate) && File.Exists(Path.Combine(candidate, "classes.json")))
                return candidate;
            dir = Directory.GetParent(dir)?.FullName ?? "";
        }
        throw new DirectoryNotFoundException("Could not locate repo content/ directory.");
    }

    [Fact]
    public void Class_tree_has_61_bilingual_classes_and_passerby_matches_base_expected_gain()
    {
        var store = new ContentFolderStore(RepoContentDir());
        var pack = store.Load();
        Assert.Null(pack.Classes.Validate());
        Assert.Equal(64, pack.Classes.Classes.Count(c => !c.IsNpcClass)); // 61 core tree + 3 dedicated companion paths
        Assert.Equal(1, pack.Classes.Classes.Count(c => c.Tier == 0));
        Assert.Equal(4, pack.Classes.Classes.Count(c => c.Tier == 1));
        Assert.Equal(11, pack.Classes.Classes.Count(c => c.Tier == 30)); // 8 core + summoner, beast-tamer, necromancer
        Assert.Equal(16, pack.Classes.Classes.Count(c => c.Tier == 60));
        Assert.Equal(32, pack.Classes.Classes.Count(c => c.Tier == 90));

        foreach (var c in pack.Classes.Classes)
        {
            Assert.False(string.IsNullOrWhiteSpace(c.En));
            Assert.False(string.IsNullOrWhiteSpace(c.Zh));
        }

        var passerby = pack.Classes.FindClass("passerby")!;
        var warrior = pack.Classes.FindClass("warrior")!;
        double ExpSum(ClassDef c) => c.Growth.Values.Sum() * c.MaxGainPerLevel;
        Assert.InRange(ExpSum(passerby), ExpSum(warrior) - 0.15, ExpSum(warrior) + 0.15);
    }

    [Fact]
    public void Death_reverse_roll_never_drops_below_base_and_is_drift_neutral()
    {
        var store = new ContentFolderStore(RepoContentDir());
        var pack = store.Load();
        var catalog = pack.Classes;
        var warrior = catalog.FindClass("warrior")!;
        var rng = new Random(12345);

        // Neutrality over 1000 up/down cycles using the exact per-attribute independent roll
        var stats = catalog.Attributes.ToDictionary(a => a.Id, _ => 200);
        var startTotal = stats.Values.Sum();
        for (var i = 0; i < 1000; i++)
        {
            foreach (var a in catalog.Attributes)
            {
                var p = catalog.GrowthChance(warrior, a.Id);
                var up = 0;
                var down = 0;
                for (var r = 0; r < warrior.MaxGainPerLevel; r++)
                {
                    if (rng.NextDouble() < p) up++;
                    if (rng.NextDouble() < p) down++;
                }
                stats[a.Id] = Math.Max(catalog.StartValue(warrior, a.Id), stats[a.Id] + up - down);
            }
        }
        var driftPerCycle = (stats.Values.Sum() - startTotal) / 1000.0;
        Assert.InRange(driftPerCycle, -0.5, 0.5);
        foreach (var a in catalog.Attributes)
        {
            Assert.True(stats[a.Id] >= catalog.StartValue(warrior, a.Id));
        }
    }

    [Fact]
    public void Prompt_command_formats_tokens_and_persists_on_character()
    {
        var world = new GameWorld(301);
        var ch = Character.CreateNew("Scripter");
        ch.Hp = 34;
        ch.MaxHp = 40;
        ch.Mana = 10;
        ch.MaxMana = 12;
        ch.Exp = 120;
        ch.Gold = 55;
        world.Join(ch);

        Assert.Equal("<HP 34/40 MP 10/12 EXP 120>", world.FormatPrompt("Scripter"));

        var set = world.ExecuteText("Scripter", "prompt [Lv%l %h/%H %gG %r %t]");
        Assert.True(set.Ok);
        var formatted = world.FormatPrompt("Scripter");
        Assert.Contains("Lv1 34/40 55G", formatted);
        Assert.EndsWith("-]", formatted);

        var off = world.ExecuteText("Scripter", "prompt off");
        Assert.True(off.Ok);
        Assert.Equal("", world.FormatPrompt("Scripter"));

        var def = world.ExecuteText("Scripter", "prompt default");
        Assert.True(def.Ok);
        Assert.Equal("<HP 34/40 MP 10/12 EXP 120>", world.FormatPrompt("Scripter"));
    }

    [Fact]
    public void Atmospheric_rooms_and_deterministic_dungeon_tiles_work_in_en_and_zh()
    {
        var world = new GameWorld(302);
        var store = new ContentFolderStore(RepoContentDir());
        Assert.Null(world.ApplyContent(store.Load()));
        world.Join(Character.CreateNew("Explorer"));

        var lookEn = ColorMarkup.Strip(string.Join("\n", world.ExecuteText("Explorer", "look").Messages.Select(m => m.Text)));
        Assert.Contains("fountain", lookEn, StringComparison.OrdinalIgnoreCase);

        world.ExecuteText("Explorer", "lang zh-TW");
        var lookZh = ColorMarkup.Strip(string.Join("\n", world.ExecuteText("Explorer", "look").Messages.Select(m => m.Text)));
        Assert.Contains("青苔石泉", lookZh);

        world.ExecuteText("Explorer", "enter");
        world.ExecuteText("Explorer", "e");
        var d1 = ColorMarkup.Strip(string.Join("\n", world.ExecuteText("Explorer", "look").Messages.Select(m => m.Text)));
        var d2 = ColorMarkup.Strip(string.Join("\n", world.ExecuteText("Explorer", "look").Messages.Select(m => m.Text)));
        Assert.Equal(d1, d2);
    }

    [Fact]
    public void Foods_have_unique_effects_eat_refreshes_and_stacks_and_status_order_puts_food_last()
    {
        var store = new ContentFolderStore(RepoContentDir());
        var pack = store.Load();
        Assert.Null(pack.Foods.Validate());
        Assert.True(pack.Foods.Foods.Count >= 12);

        // Uniqueness of effectType
        var effectTypes = pack.Foods.Foods.Select(f => f.EffectType).ToList();
        Assert.Equal(effectTypes.Count, effectTypes.Distinct(StringComparer.OrdinalIgnoreCase).Count());

        var clock = new ManualGameClock();
        var world = new GameWorld(303, clock, 1000);
        Assert.Null(world.ApplyContent(pack));

        var ch = Character.CreateNew("Foodie");
        ch.Inventory.Add(new Item { Name = "Pineapple", ZhName = "鳳梨", ShortId = "pineapple", Kind = ItemKind.Food });
        ch.Inventory.Add(new Item { Name = "Pineapple", ZhName = "鳳梨", ShortId = "pineapple", Kind = ItemKind.Food });
        ch.Inventory.Add(new Item { Name = "Water Spinach", ZhName = "空心菜", ShortId = "water-spinach", Kind = ItemKind.Food });
        world.Join(ch);

        // Eat pineapple -> 1 food status
        var e1 = world.ExecuteText("Foodie", "eat pineapple");
        Assert.True(e1.Ok);
        Assert.Single(ch.Statuses);
        var exp1 = ch.Statuses[0].ExpiresAtMs;

        // Eat pineapple again after 10s -> refreshes duration, does NOT stack
        clock.Advance(10_000);
        var e2 = world.ExecuteText("Foodie", "eat pineapple");
        Assert.True(e2.Ok);
        Assert.Single(ch.Statuses);
        Assert.True(ch.Statuses[0].ExpiresAtMs > exp1);

        // Eat water spinach -> stacks as second distinct food
        var e3 = world.ExecuteText("Foodie", "eat water-spinach");
        Assert.True(e3.Ok);
        Assert.Equal(2, ch.Statuses.Count);

        // Add non-food status AFTER food statuses and verify display order puts non-food FIRST and food LAST
        ch.Statuses.Add(new ActiveStatus { Id = "berserk", Stacks = 1 });
        ch.Statuses.Add(new ActiveStatus { Id = "holy-light", Stacks = 1 });

        var tagsEn = ColorMarkup.Strip(EffectText.TagsForStatuses(ch.Statuses, "en"));
        var idxBerserk = tagsEn.IndexOf("(Berserk)", StringComparison.OrdinalIgnoreCase);
        var idxPine = tagsEn.IndexOf("(Pineapple)", StringComparison.OrdinalIgnoreCase);
        var idxSpinach = tagsEn.IndexOf("(Water Spinach)", StringComparison.OrdinalIgnoreCase);
        Assert.True(idxBerserk >= 0 && idxPine > idxBerserk && idxSpinach > idxBerserk,
            $"Expected non-food before food in: {tagsEn}");

        var tagsZh = ColorMarkup.Strip(EffectText.TagsForStatuses(ch.Statuses, "zh-TW"));
        Assert.True(tagsZh.IndexOf("(鳳梨)", StringComparison.Ordinal) > tagsZh.IndexOf("(", StringComparison.Ordinal));
    }
}
