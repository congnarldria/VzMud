using Game.Core;
using Game.Server;

namespace Game.Tests;

public class ColorLootRespawnTests
{
    [Fact]
    public void Look_shows_english_ids_and_color_markup()
    {
        var world = new GameWorld(71);
        world.Join(Character.CreateNew("Ann"));
        world.ExecuteText("Ann", "enter");
        world.ExecuteText("Ann", "e");
        var room = world.ExecuteText("Ann", "e");
        var text = string.Join("\n", room.Messages.Select(m => m.Text));
        Assert.Contains("Goblin (goblin)", ColorMarkup.Strip(text));
        Assert.Contains(ColorMarkup.Start, text);

        var inv = world.ExecuteText("Ann", "i");
        Assert.Contains(inv.Messages, m => ColorMarkup.Strip(m.Text).Contains("potion"));
        Assert.Contains(inv.Messages, m => ColorMarkup.Strip(m.Text).Contains("(potion") || ColorMarkup.Strip(m.Text).Contains("(sword"));
    }

    [Fact]
    public void Color_toggle_is_saved_on_the_character()
    {
        var world = new GameWorld(72);
        world.Join(Character.CreateNew("Ann"));
        Assert.True(world.GetPlayer("Ann")!.Character.ColorEnabled);
        var off = world.ExecuteText("Ann", "color off");
        Assert.Contains(off.Messages, m => m.Text.Contains("off"));
        Assert.False(world.GetPlayer("Ann")!.Character.ColorEnabled);
        world.ExecuteText("Ann", "color on");
        Assert.True(world.GetPlayer("Ann")!.Character.ColorEnabled);
    }

    [Fact]
    public void Color_markup_strips_for_plain_text_and_emits_ansi_when_enabled()
    {
        var marked = ColorMarkup.Wrap("monster", "Goblin (goblin)");
        Assert.Equal("Goblin (goblin)", ColorMarkup.Strip(marked));
        var ansi = ColorMarkup.ToAnsi(marked, true);
        Assert.Contains("\u001b[31m", ansi);
        Assert.Equal("Goblin (goblin)", ColorMarkup.ToAnsi(marked, false));
    }

    [Fact]
    public void Help_and_look_do_not_reveal_drop_chances()
    {
        var world = new GameWorld(73);
        world.Join(Character.CreateNew("Ann"));
        var help = world.ExecuteText("Ann", "help");
        Assert.DoesNotContain(help.Messages, m => m.Text.Contains("chance") || m.Text.Contains("drop table"));
        world.ExecuteText("Ann", "enter");
        world.ExecuteText("Ann", "e");
        var look = world.ExecuteText("Ann", "look goblin");
        Assert.DoesNotContain(look.Messages, m => m.Text.Contains("chance") || m.Text.Contains("respawn"));
        var denied = world.ExecuteText("Ann", "debug drops");
        Assert.Contains(denied.Messages, m => m.Text.Contains("Only admins") || m.Text.Contains("admin"));
    }

    [Fact]
    public void Victory_leaves_a_corpse_and_respawns_at_the_original_spot()
    {
        var clock = new ManualGameClock();
        var world = new GameWorld(74, clock, 1000);
        world.Admins.Add("Ann");
        world.Join(Character.CreateNew("Ann"));
        world.ExecuteText("Ann", "enter");
        world.ExecuteText("Ann", "e");
        world.ExecuteText("Ann", "e");
        world.ExecuteText("Ann", "kill g");
        world.ExecuteText("Ann", "auto");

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
        Assert.False(world.Map[3, 1].HasMonsters);
        Assert.NotEmpty(world.Map[3, 1].Corpses);

        clock.Advance(59_000);
        world.TickCombat();
        Assert.False(world.Map[3, 1].HasMonsters);

        clock.Advance(2_000);
        world.TickCombat();
        Assert.True(world.Map[3, 1].HasMonsters);
        Assert.Equal("goblin-1", world.Map[3, 1].Monsters[0].PlacementId);

        clock.Advance(1_000);
        world.TickCombat();
        Assert.Single(world.Map[3, 1].Monsters);
    }

    [Fact]
    public void Corpses_decay_after_the_configured_time()
    {
        var clock = new ManualGameClock();
        var world = new GameWorld(75, clock, 1000);
        var pack = ContentPack.CreateBuiltIn();
        pack.World.CorpseDecaySeconds = 5;
        Assert.Null(world.ApplyContent(pack));
        world.Join(Character.CreateNew("Ann"));
        world.ExecuteText("Ann", "enter");
        world.ExecuteText("Ann", "e");
        world.ExecuteText("Ann", "e");
        world.ExecuteText("Ann", "kill g");
        world.ExecuteText("Ann", "auto");
        for (var i = 0; i < 40 && world.GetPlayer("Ann")!.BattleId != null; i++)
        {
            clock.Advance(1000);
            world.TickAuto();
            world.TickCombat();
        }

        Assert.NotEmpty(world.Map[3, 1].Corpses);
        clock.Advance(6_000);
        world.TickCombat();
        Assert.Empty(world.Map[3, 1].Corpses);
    }

    [Fact]
    public void Colors_json_hot_reload_changes_the_scheme()
    {
        var dir = Path.Combine(Path.GetTempPath(), "vzmud-colors-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var store = new ContentFolderStore(dir);
        store.SeedIfMissing(ContentPack.CreateBuiltIn());
        var world = new GameWorld(76);
        world.ContentStore = store;
        Assert.Null(world.ApplyContent(store.Load()));
        File.WriteAllText(Path.Combine(dir, "colors.json"), "{ \"codes\": { \"monster\": \"35\", \"reset\": \"0\" } }");
        using var watcher = new ContentWatcher(store, world, _ => { });
        Assert.True(watcher.ReloadNow("test"));
        Assert.Equal("35", ColorMarkup.Current.Code("monster"));
        ColorMarkup.SetScheme(ColorScheme.CreateDefault());
    }
}
