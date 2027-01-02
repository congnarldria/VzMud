using Game.Core;
using Game.Server;

namespace Game.Tests;

public class GameplayBatchTests
{
    private static string RepoContentDir()
    {
        var dir = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(dir))
        {
            var candidate = Path.Combine(dir, "content");
            if (Directory.Exists(candidate) && File.Exists(Path.Combine(candidate, "skills.json")))
            {
                return candidate;
            }
            dir = Directory.GetParent(dir)?.FullName ?? "";
        }
        throw new DirectoryNotFoundException("Could not locate repo content/ directory.");
    }

    [Fact]
    public void Skills_json_has_399_distinct_bilingual_skills_within_rarity_score_bands()
    {
        var store = new ContentFolderStore(RepoContentDir());
        var pack = store.Load();
        Assert.Null(pack.Skills.Validate());
        Assert.Equal(399, pack.Skills.Skills.Count);
        Assert.Equal(10, pack.Skills.Rarities.Count);

        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ens = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var zhs = new HashSet<string>(StringComparer.Ordinal);
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var s in pack.Skills.Skills)
        {
            Assert.True(ids.Add(s.Id), $"Duplicate skill id: {s.Id}");
            Assert.True(ens.Add(s.En), $"Duplicate skill en: {s.En}");
            Assert.True(zhs.Add(s.Zh), $"Duplicate skill zh: {s.Zh}");
            Assert.False(string.IsNullOrWhiteSpace(s.DescriptionEn));
            Assert.False(string.IsNullOrWhiteSpace(s.DescriptionZh));

            var rarity = pack.Skills.FindRarity(s.Rarity);
            Assert.NotNull(rarity);
            var score = pack.Skills.Score(s);
            Assert.InRange(score, rarity!.ScoreMin - 0.001, rarity.ScoreMax + 0.001);

            counts[s.Rarity] = counts.GetValueOrDefault(s.Rarity) + 1;
        }

        var ordered = pack.Skills.Rarities.OrderBy(r => r.Rank).ToList();
        for (var i = 1; i < ordered.Count; i++)
        {
            Assert.True(counts[ordered[i].Id] <= counts[ordered[i - 1].Id],
                $"Expected geometric decrease from {ordered[i - 1].Id} ({counts[ordered[i - 1].Id]}) to {ordered[i].Id} ({counts[ordered[i].Id]})");
        }
        Assert.True(counts["common"] >= 100);
        Assert.True(counts["singular"] <= 10);
    }

    [Fact]
    public void All_content_json_entries_have_both_en_and_zh_tw()
    {
        var store = new ContentFolderStore(RepoContentDir());
        var pack = store.Load();
        Assert.Null(pack.Validate());

        Assert.NotEmpty(pack.Items);
        foreach (var item in pack.Items)
        {
            Assert.False(string.IsNullOrWhiteSpace(item.Name), $"Item {item.Id} missing en Name");
            Assert.False(string.IsNullOrWhiteSpace(item.Zh), $"Item {item.Id} missing Zh");
        }

        Assert.NotEmpty(pack.Templates);
        foreach (var npc in pack.Templates)
        {
            Assert.False(string.IsNullOrWhiteSpace(npc.Name), $"Npc {npc.Id} missing en Name");
            Assert.False(string.IsNullOrWhiteSpace(npc.Zh), $"Npc {npc.Id} missing Zh");
        }

        foreach (var mod in pack.Modifiers.Modifiers)
        {
            Assert.False(string.IsNullOrWhiteSpace(mod.En), $"Modifier {mod.Id} missing En");
            Assert.False(string.IsNullOrWhiteSpace(mod.Zh), $"Modifier {mod.Id} missing Zh");
        }

        foreach (var ench in pack.Enchantments.Enchantments)
        {
            Assert.False(string.IsNullOrWhiteSpace(ench.En), $"Enchant {ench.Id} missing En");
            Assert.False(string.IsNullOrWhiteSpace(ench.Zh), $"Enchant {ench.Id} missing Zh");
        }

        foreach (var st in pack.Enchantments.Statuses)
        {
            Assert.False(string.IsNullOrWhiteSpace(st.En), $"Status {st.Id} missing En");
            Assert.False(string.IsNullOrWhiteSpace(st.Zh), $"Status {st.Id} missing Zh");
        }

        foreach (var g in pack.Gems.Gems)
        {
            Assert.False(string.IsNullOrWhiteSpace(g.Name), $"Gem {g.Id} missing Name");
            Assert.False(string.IsNullOrWhiteSpace(g.Zh), $"Gem {g.Id} missing Zh");
        }

        foreach (var q in pack.Quality.Grades)
        {
            Assert.False(string.IsNullOrWhiteSpace(q.En), $"Quality {q.Id} missing En");
            Assert.False(string.IsNullOrWhiteSpace(q.Zh), $"Quality {q.Id} missing Zh");
        }

        Assert.Equal(10, pack.Quality.Grades.Count);
        Assert.Equal("Fine", pack.Quality.Grades[0].En);
        Assert.Equal("Godforged", pack.Quality.Grades[9].En);
    }

    [Fact]
    public void Upgrade_chance_formula_matches_30_percent_plus_minus_10_clamped_5_to_95()
    {
        var up = UpgradeCatalog.CreateDefault();
        Assert.Equal(0.30, up.ChanceForGrades(1, 3, 3), 4);
        Assert.Equal(0.40, up.ChanceForGrades(1, 4, 3), 4);
        Assert.Equal(0.20, up.ChanceForGrades(1, 2, 3), 4);
        Assert.Equal(0.95, up.ChanceForGrades(1, 10, 1), 4);
        Assert.Equal(0.05, up.ChanceForGrades(1, 1, 10), 4);
    }

    [Fact]
    public void Anomaly_item_rescue_at_shop_restores_grade_and_keeps_plus_n_enchants_and_gems()
    {
        var world = new GameWorld(202);
        var store = new ContentFolderStore(RepoContentDir());
        Assert.Null(world.ApplyContent(store.Load()));

        var ch = Character.CreateNew("Rescuer");
        ch.Gold = 5000;
        var sword = new Item
        {
            Name = "Shortsword",
            ZhName = "短劍",
            ShortId = "test-blade",
            Kind = ItemKind.Weapon,
            AtkBonus = 4,
            UpgradeLevel = 5,
            QualityId = "heroic",
            Anomaly = true,
            SocketCount = 1,
            OriginalClasses = new List<string>(),
            Classes = new List<string> { "mage" },
            Enchantments = new List<AppliedEnchantment> { new AppliedEnchantment { Id = "flaming", Power = 1 } },
            Sockets = new List<string> { "ruby:rough" },
            Skills = new List<string> { "banana-peel-paradox" }
        };
        ch.Inventory.Add(sword);
        world.Join(ch);
        ch.TownRoom = TownRoom.Tavern;
        world.ExecuteText("Rescuer", "look");

        var res = world.ExecuteText("Rescuer", "rescue test-blade");
        Assert.True(res.Ok, string.Join(" ", res.Messages.Select(m => m.Text)));
        Assert.False(sword.Anomaly);
        Assert.Empty(sword.Skills);
        Assert.Empty(sword.Classes);
        Assert.Equal(5, sword.UpgradeLevel);
        Assert.Equal("heroic", sword.QualityId);
        Assert.Single(sword.Enchantments);
        Assert.Single(sword.Sockets.Where(s => !string.IsNullOrWhiteSpace(s)));
    }

    [Fact]
    public void Gem_socket_and_unsocket_work_and_unsocket_costs_gold()
    {
        var world = new GameWorld(203);
        var ch = Character.CreateNew("Jeweler");
        ch.Gold = 500;
        var sword = new Item
        {
            Name = "Shortsword",
            ZhName = "短劍",
            ShortId = "test-blade",
            Kind = ItemKind.Weapon,
            AtkBonus = 3,
            SocketCount = 2,
            Sockets = new List<string> { "", "" }
        };
        var gem = new Item
        {
            Name = "Ruby",
            ZhName = "紅寶石",
            ShortId = "ruby",
            Kind = ItemKind.Misc,
            GemId = "ruby",
            GemTier = "rough"
        };
        ch.Inventory.Add(sword);
        ch.Inventory.Add(gem);
        world.Join(ch);

        var sock = world.ExecuteText("Jeweler", "socket ruby test-blade");
        Assert.True(sock.Ok, string.Join(" ", sock.Messages.Select(m => m.Text)));
        Assert.Single(sword.Sockets.Where(s => !string.IsNullOrWhiteSpace(s)));

        var beforeGold = ch.Gold;
        var unsock = world.ExecuteText("Jeweler", "unsocket test-blade");
        Assert.True(unsock.Ok, string.Join(" ", unsock.Messages.Select(m => m.Text)));
        Assert.Empty(sword.Sockets.Where(s => !string.IsNullOrWhiteSpace(s)));
        Assert.True(ch.Gold < beforeGold);
    }

    [Fact]
    public void Cast_bless_applies_status_and_expires_on_heartbeat()
    {
        var clock = new ManualGameClock();
        var world = new GameWorld(204, clock, 1000);
        var ch = Character.CreateNew("Caster");
        ch.Mana = 30;
        ch.MaxMana = 30;
        world.Join(ch);

        var cast = world.ExecuteText("Caster", "cast bless");
        Assert.True(cast.Ok, string.Join(" ", cast.Messages.Select(m => m.Text)));
        var player = world.GetPlayer("Caster")!;
        Assert.NotEmpty(player.Character.Statuses);
        Assert.True(ch.Mana < 30);

        clock.Advance(600_000);
        world.TickCombat();
        Assert.Empty(player.Character.Statuses);
    }

    [Fact]
    public void No_apples_in_content_or_localisation()
    {
        var contentDir = RepoContentDir();
        var repoRoot = Directory.GetParent(contentDir)!.FullName;
        var files = Directory.GetFiles(contentDir, "*.json").ToList();
        files.Add(Path.Combine(repoRoot, "src", "Game.Contracts", "Loc.cs"));

        foreach (var file in files)
        {
            var text = File.ReadAllText(file);
            Assert.DoesNotMatch(new System.Text.RegularExpressions.Regex(@"\bapples?\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase), text);
            Assert.DoesNotContain("蘋果", text, StringComparison.Ordinal);
            Assert.DoesNotContain("苹果", text, StringComparison.Ordinal);
        }
    }
}
