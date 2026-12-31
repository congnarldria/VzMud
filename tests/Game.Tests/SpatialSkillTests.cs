using Game.Core;
using Game.Server;

namespace Game.Tests;

public class SpatialSkillTests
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
    public void Spatial_skills_catalog_has_13_bilingual_skills_and_validates()
    {
        var catalog = SpatialSkillCatalog.CreateDefault();
        Assert.Null(catalog.Validate());
        Assert.Equal(13, catalog.Skills.Count);
        foreach (var s in catalog.Skills)
        {
            Assert.False(string.IsNullOrWhiteSpace(s.En));
            Assert.False(string.IsNullOrWhiteSpace(s.Zh));
            Assert.False(string.IsNullOrWhiteSpace(s.TileLineEn));
            Assert.False(string.IsNullOrWhiteSpace(s.TileLineZh));
            Assert.NotEmpty(s.Classes);
        }
    }

    [Fact]
    public void Spatial_skill_enforces_class_range_mana_persists_ticks_and_expires()
    {
        var clock = new ManualGameClock();
        var world = new GameWorld(501, clock, 1000);
        Assert.Null(world.ApplyContent(new ContentFolderStore(RepoContentDir()).Load()));

        // Passerby cannot cast Flame Field
        var passer = Character.CreateNew("Passer");
        passer.Mana = 30;
        passer.MaxMana = 30;
        world.Join(passer);
        world.ExecuteText("Passer", "enter");
        var denied = world.ExecuteText("Passer", "cast flame-field here");
        Assert.False(denied.Ok);

        // Elementalist (tier 60 Mage) can cast Flame Field
        var mage = Character.CreateNew("Pyro");
        mage.ClassId = "elementalist";
        mage.Mana = 30;
        mage.MaxMana = 30;
        world.Join(mage);
        world.ExecuteText("Pyro", "enter");

        // Out of range rejected
        var tooFar = world.ExecuteText("Pyro", "cast flame-field 12 1");
        Assert.False(tooFar.Ok);

        // Cast on east tile (2,1)
        var cast = world.ExecuteText("Pyro", "cast flame-field e");
        Assert.True(cast.Ok, string.Join(" ", cast.Messages.Select(m => m.Text)));
        Assert.True(mage.Mana < 30);
        Assert.Single(world.Map[2, 1].TileEffects);

        // Step east and check coloured room line
        world.ExecuteText("Pyro", "e");
        var look = ColorMarkup.Strip(string.Join("\n", world.ExecuteText("Pyro", "look").Messages.Select(m => m.Text)));
        Assert.Contains("The ground here burns. (Flame Field)", look);

        // Place a monster on (2,1) and verify heartbeat tick damages it
        var mon = new MonsterSpawn { TemplateId = "goblin", Name = "Goblin", Hp = 20, MaxHp = 20 };
        world.Map[2, 1].Monsters.Add(mon);
        clock.Advance(1500);
        world.TickCombat();
        Assert.True(mon.Hp < 20);

        // Advance past 15s duration and verify expiry
        clock.Advance(20_000);
        world.TickCombat();
        Assert.Empty(world.Map[2, 1].TileEffects);
    }

    [Fact]
    public void Stone_wall_blocks_entry_and_gravity_well_respects_four_per_tile_limit()
    {
        var clock = new ManualGameClock();
        var world = new GameWorld(502, clock, 1000);
        Assert.Null(world.ApplyContent(new ContentFolderStore(RepoContentDir()).Load()));
        var titan = Character.CreateNew("Titan");
        titan.ClassId = "titan-breaker";
        titan.Mana = 50;
        titan.MaxMana = 50;
        world.Join(titan);
        world.ExecuteText("Titan", "enter");

        // Raise Stone Wall on east tile (2,1)
        var wall = world.ExecuteText("Titan", "cast stone-wall e");
        Assert.True(wall.Ok);
        var blocked = world.ExecuteText("Titan", "e");
        Assert.Equal(1, titan.X); // stayed at (1,1)

        // Gravity Well on (1,1) pulls from (2,1) up to 4-per-tile limit
        world.Map[1, 1].Monsters.Clear();
        for (var i = 0; i < 4; i++) world.Map[1, 1].Monsters.Add(new MonsterSpawn { TemplateId = "slime", Hp = 10, MaxHp = 10 });
        world.Map[2, 1].Monsters.Add(new MonsterSpawn { TemplateId = "goblin", Hp = 10, MaxHp = 10 });

        var gw = world.ExecuteText("Titan", "cast gravity-well here");
        Assert.True(gw.Ok);
        clock.Advance(1500);
        world.TickCombat();
        Assert.Equal(4, world.Map[1, 1].Monsters.Count); // respected 4-per-tile cap!
    }

    [Fact]
    public void Exit_color_is_bold_bright_blue()
    {
        Assert.Equal("1;94", ColorScheme.CreateDefault().Code("exit"));
    }
}
