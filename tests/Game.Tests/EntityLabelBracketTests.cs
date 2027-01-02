using Game.Core;
using Game.Server;

namespace Game.Tests;

public sealed class EntityLabelBracketTests
{
    private readonly GameWorld _world;
    private readonly Character _c;
    private readonly List<(string Where, string Text)> _outputs = new List<(string, string)>();

    public EntityLabelBracketTests()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "content", "world.json")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        _world = new GameWorld(4160, new ManualGameClock());
        Assert.Null(_world.ApplyContent(new ContentFolderStore(Path.Combine(dir!.FullName, "content")).Load()));
        _c = Character.CreateNew("Labels");
        _world.Admins.Add(_c.Name);
        _world.Join(_c);
        Run("godmode on");
        _outputs.Clear();
    }

    private DungeonTile Tile => _world.Map[_c.X, _c.Y];

    private static string Plain(string? text)
    {
        var value = ColorMarkup.Strip(text ?? "");
        var sb = new System.Text.StringBuilder();
        for (var i = 0; i < value.Length; i++)
        {
            if (value[i] == WebEntityMarkup.Open)
            {
                var sep = value.IndexOf(WebEntityMarkup.Sep, i + 1);
                if (sep >= 0) { i = sep; continue; }
            }
            if (value[i] == WebEntityMarkup.Close) continue;
            if (value[i] == (char)27)
            {
                var j = i + 2;
                while (j < value.Length && value[j] != 'm') j++;
                i = j;
                continue;
            }
            sb.Append(value[i]);
        }
        return sb.ToString();
    }

    private string Run(string command)
    {
        var result = _world.ExecuteText(_c.Name, command);
        var lines = new List<string>();
        foreach (var m in result.Messages)
        {
            if (m.ActorName != _c.Name) continue;
            lines.Add(Plain(m.Text));
            _outputs.Add((command, Plain(m.Text)));
            _outputs.Add((command + " [web]", Plain(_world.AnnotateWebText(_c.Name, m.Text, true))));
        }
        return string.Join("\n", lines);
    }

    private void CapturePlay(string where)
    {
        var p = _world.BuildPlayContext(_c.Name);
        foreach (var e in p.Entities) _outputs.Add((where + " web entity", Plain(e.Name)));
        foreach (var e in p.Inventory) _outputs.Add((where + " web bag", Plain(e.Name)));
        foreach (var e in p.GearTargets) _outputs.Add((where + " web gear", Plain(e.Name)));
        foreach (var e in p.Shop) _outputs.Add((where + " web shop", Plain(e.Name)));
    }

    private void AddName(HashSet<string> tokens, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        tokens.Add(value!);
        var end = value!.IndexOfAny(new[] { '(', '（' });
        if (end > 0) tokens.Add(value.Substring(0, end).Trim());
    }

    private HashSet<string> NameTokens()
    {
        var tokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Goblin", "goblin", "哥布林", "Chest", "chest", "Box", "Brew", "tonic", "Potion",
            "Healing Potion", "Mango", "mango", "Rat", "rat", "Training Shortsword", "sword", "藥湯", "治療藥水"
        };
        foreach (var t in _world.Content.Templates) { AddName(tokens,t.Id); AddName(tokens,t.Name); AddName(tokens,t.Zh); }
        foreach (var t in _world.Content.Items) { AddName(tokens,t.Id); AddName(tokens,t.Name); AddName(tokens,t.Zh); }
        foreach (var t in _world.Content.Foods.Foods) { AddName(tokens,t.Id); AddName(tokens,t.En); AddName(tokens,t.Zh); }
        foreach (var t in _world.State.LiveNpcs) { AddName(tokens,t.TemplateId); AddName(tokens,t.Name); AddName(tokens,t.ZhName); }
        foreach (var t in _c.Inventory) { AddName(tokens,EntityLabel.ItemId(t)); AddName(tokens,t.Name); AddName(tokens,t.ZhName); AddName(tokens,t.Kind.ToString()); }
        return tokens;
    }

    private List<string> Duplicates(string text, HashSet<string> tokens)
    {
        bool IsName(string value, HashSet<string> set)
        {
            value = value.Trim();
            if (set.Contains(value)) return true;
            var space = value.LastIndexOf(' ');
            if (space <= 0 || space == value.Length - 1) return false;
            return value.Substring(space + 1).All(char.IsDigit) && set.Contains(value.Substring(0, space));
        }

        var found = new List<string>();
        var groups = new List<(int Start, int End, string Value)>();
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] != '(' && text[i] != '（') continue;
            var close = text[i] == '(' ? ')' : '）';
            var end = text.IndexOf(close, i + 1);
            if (end < 0) continue;
            var inner = text.Substring(i + 1, end - i - 1);
            if (inner.IndexOfAny(new[] { '(', '（', (char)10, (char)13 }) >= 0) continue;
            groups.Add((i, end + 1, inner));
        }
        for (var i = 1; i < groups.Count; i++)
        {
            var first = groups[i - 1];
            var second = groups[i];
            if (second.Start < first.End || !string.IsNullOrWhiteSpace(text.Substring(first.End, second.Start - first.End))) continue;
            if (IsName(first.Value, tokens) && (IsName(second.Value, tokens) || IsName(second.Value, KnownIds())))
                found.Add(text.Substring(first.Start, second.End - first.Start));
        }
        return found;
    }

    private HashSet<string>? _ids;
    private HashSet<string> KnownIds()
    {
        if (_ids != null) return _ids;
        _ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "goblin", "chest", "tonic", "potion", "mango", "rat", "sword" };
        foreach (var t in _world.Content.Templates) _ids.Add(t.Id);
        foreach (var t in _world.Content.Items) _ids.Add(t.Id);
        foreach (var t in _world.Content.Foods.Foods) _ids.Add(t.Id);
        foreach (var t in _c.Inventory) _ids.Add(EntityLabel.ItemId(t));
        return _ids;
    }

    [Theory]
    [InlineData("en", false)]
    [InlineData("zh-TW", false)]
    [InlineData("en", true)]
    [InlineData("zh-TW", true)]
    public void Rendered_entities_have_only_one_name_or_id_bracket(string lang, bool annotatedContent)
    {
        _c.Lang = lang;
        var zh = lang == "zh-TW";
        string En(string name, string id) => annotatedContent ? name + "(" + id + ")" : name;
        string Zh(string name, string english) => annotatedContent ? name + " (" + english + ")" : name;

        var startingRoom = _c.TownRoom;
        _c.Area = AreaKind.Town;
        _c.TownRoom = TownRoom.Tavern;
        var barkeep = _world.State.LiveNpcs.Single(n => n.TemplateId == "barkeep");
        var barkEn = barkeep.Name;
        if (annotatedContent)
        {
            barkeep.Name = En(barkeep.Name, "barkeep");
            barkeep.ZhName = Zh(string.IsNullOrWhiteSpace(barkeep.ZhName) ? "酒館老闆" : barkeep.ZhName, barkEn);
        }
        barkeep.Statuses.Add(new ActiveStatus { Id = "weaken", ExpiresAtMs = long.MaxValue });

        var potion = new Item { Name = En("Healing Potion", "potion"), ZhName = annotatedContent ? Zh("治療藥水", "Healing Potion") : "", ShortId = "potion", Kind = ItemKind.Potion, HealAmount = 12 };
        var tonic = new Item { Name = annotatedContent ? "Brew(Potion)" : "Brew", ZhName = annotatedContent ? "藥湯(tonic)(Brew)" : "藥湯", ShortId = "tonic", Kind = ItemKind.Potion, HealAmount = 8 };
        var mango = new Item { Name = En("Mango", "mango"), ZhName = Zh("芒果", "Mango"), ShortId = "mango", Kind = ItemKind.Food };
        _c.Inventory.Clear();
        _c.Inventory.Add(potion);
        _c.Inventory.Add(tonic);
        _c.Inventory.Add(mango);

        var room = Run("look");
        Assert.Contains("(barkeep)", room);
        var npcName = zh ? (annotatedContent ? "酒館老闆" : NpcChineseName(barkeep)) : barkEn;
        Assert.Contains(npcName + "(barkeep)", room);
        Assert.Contains("(barkeep)", Run("look barkeep"));
        Run("look tonic");

        var shop = Run("list");
        Assert.Contains("(potion)", shop);
        var bag = Run("inventory");
        Assert.Contains((zh ? "治療藥水" : "Healing Potion") + "(potion)", bag);
        Assert.Contains((zh ? "藥湯" : "Brew") + "(tonic)", bag);
        Assert.Contains((zh ? "芒果" : "Mango") + "(mango)", bag);
        CapturePlay("tavern");

        _c.TownRoom = startingRoom;
        Run("enter");
        Assert.Equal(AreaKind.Dungeon, _c.Area);
        var tile = Tile;
        tile.Monsters.Clear();
        tile.Npcs.Clear();
        tile.Chests.Clear();
        tile.Corpses.Clear();
        tile.GroundItems.Clear();
        var goblin = new MonsterSpawn
        {
            PlacementId = "label-goblin", TemplateId = "goblin",
            Name = En("Goblin", "goblin"), ZhName = Zh("哥布林", "Goblin"),
            Hp = 100, MaxHp = 100, Atk = 1, Aggressive = false
        };
        goblin.Statuses.Add(new ActiveStatus { Id = "weaken", ExpiresAtMs = long.MaxValue });
        tile.Monsters.Add(goblin);
        tile.Chests.Add(new Chest { Id = "chest", Name = annotatedContent ? "Box(chest)" : "Box" });
        tile.GroundItems.Add(new Item { Name = En("Mango", "mango"), ZhName = Zh("芒果", "Mango"), ShortId = "mango", Kind = ItemKind.Food });
        tile.Corpses.Add(new Corpse
        {
            TemplateId = "rat", Name = "Rat",
            Items = { new Item { Name = En("Mango", "mango"), ZhName = Zh("芒果", "Mango"), ShortId = "mango", Kind = ItemKind.Food } }
        });

        var dungeon = Run("look");
        var goblinLabel = (zh ? "哥布林" : "Goblin") + "(goblin)";
        Assert.Contains(goblinLabel, dungeon);
        Assert.Contains(goblinLabel + " (", dungeon);
        Assert.Contains(goblinLabel, Run("look " + goblinLabel));
        Run("look goblin");
        Run("look chest");
        Run("get mango");
        CapturePlay("dungeon");

        Run("kill goblin");
        var battleId = _world.GetPlayer(_c.Name)!.BattleId;
        Assert.NotNull(battleId);
        var battle = _world.State.Battles[battleId!];
        var combat = Run("battle");
        Assert.Contains("(goblin)", combat + Plain(BattleEngine.Render(battle, lang)));
        foreach (var unit in battle.Units.Where(u => u.IsMonster)) unit.Hp = 0;

        if (_world.GetPlayer(_c.Name)!.BattleId != null)
        {
            var current = _world.GetPlayer(_c.Name)!;
            _world.State.Battles.Remove(current.BattleId!);
            current.BattleId = null;
        }
        _c.Area = AreaKind.Town;
        _c.TownRoom = TownRoom.Tavern;
        if (!_world.State.LiveNpcs.Contains(barkeep)) _world.State.LiveNpcs.Add(barkeep);
        var npcCombat = Run("kill barkeep");
        var npcBattle = _world.State.Battles[_world.GetPlayer(_c.Name)!.BattleId!];
        Assert.Contains("(barkeep)", npcCombat + Plain(BattleEngine.Render(npcBattle, lang)));
        Run("battle");
        Run("flee");
        if (_world.GetPlayer(_c.Name)!.BattleId != null)
        {
            var player = _world.GetPlayer(_c.Name)!;
            _world.State.Battles.Remove(player.BattleId!);
            player.BattleId = null;
        }

        var tokens = NameTokens();
        foreach (var pair in new[] { "酒館老闆 (Barkeep) (barkeep)", "藥水(potion)(Potion)", "藥湯(tonic)（藥湯）" })
            Assert.NotEmpty(Duplicates(pair, tokens));
        Assert.Empty(Duplicates("哥布林(goblin) (Weak)(Linkdead) (AFK) (擁擠)", tokens));
        Assert.Empty(Duplicates("Player (Linkdead) (AFK)", tokens));

        var errors = new List<string>();
        foreach (var output in _outputs)
            foreach (var duplicate in Duplicates(output.Text, tokens))
                errors.Add(output.Where + ": " + duplicate + " in: " + output.Text);
        Assert.True(errors.Count == 0, string.Join("\n", errors.Distinct()));
    }

    private static string NpcChineseName(MonsterSpawn m) => ColorMarkup.Strip(EffectText.ChineseCreatureName(m));

    [Fact]
    public void Status_tags_upgrades_and_duplicate_indexes_are_preserved()
    {
        var goblin = new MonsterSpawn { TemplateId = "goblin", Name = "Goblin", ZhName = "哥布林(goblin)" };
        goblin.Statuses.Add(new ActiveStatus { Id = "weaken", ExpiresAtMs = long.MaxValue });
        var tags = ColorMarkup.Strip(EffectText.TagsForCreatureStatuses(goblin.Statuses, "zh-TW"));
        Assert.NotEmpty(tags);
        Assert.Equal("哥布林(goblin 2)" + tags, Plain(EntityLabel.Creature(goblin, "zh-TW", 2, 2)));
        Assert.StartsWith("Goblin(goblin)", Plain(EntityLabel.Creature(goblin, "en", 1, 1)));

        var sword = new Item
        {
            Name = "Shortsword(sword)", ZhName = "短劍(Shortsword)", ShortId = "sword",
            Kind = ItemKind.Weapon, AtkBonus = 3, UpgradeLevel = 2, SocketCount = 1, QualityId = "fine"
        };
        var label = Plain(EntityLabel.Item(sword, "zh-TW", 1, 1));
        Assert.Equal("精良的短劍 +2(sword)（武器 攻擊+3） <0/1>", label);

        var chest = new Chest { Id = "chest", Opened = true };
        Assert.Equal("寶箱(chest) (空的)", Plain(EntityLabel.Chest(chest, "zh-TW", 1, 1)));

        var flagged = new MonsterSpawn { TemplateId = "goblin", Name = "Goblin", ZhName = "哥布林(goblin)(擁擠)" };
        Assert.Equal("哥布林(擁擠)(goblin)", Plain(EntityLabel.Creature(flagged, "zh-TW", 1, 1)));
    }
}
