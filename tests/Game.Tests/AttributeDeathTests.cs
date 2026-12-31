using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Game.Core;
using Game.Server;
using Xunit;

namespace Game.Tests
{
    public sealed class AttributeDeathTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "vzm-attr-" + Guid.NewGuid().ToString("N"));
        private readonly ClassCatalog _previous = ClassCatalogLive.Current;
        private string Pub => Path.Combine(_dir, "content");
        private string Priv => Path.Combine(_dir, "private");
        private string Accounts => Path.Combine(_dir, "accounts");

        public AttributeDeathTests()
        {
            foreach (var file in Directory.GetFiles(SourceContent()))
            {
                Directory.CreateDirectory(Pub);
                File.Copy(file, Path.Combine(Pub, Path.GetFileName(file)));
            }
            Directory.CreateDirectory(Priv);
        }

        public void Dispose()
        {
            ClassCatalogLive.Set(_previous);
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
        }

        private static string SourceContent()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "content", "classes.json")))
                dir = dir.Parent;
            Assert.NotNull(dir);
            return Path.Combine(dir!.FullName, "content");
        }

        private static string ClassContent(string id)
        {
            var root = JsonNode.Parse(File.ReadAllText(Path.Combine(SourceContent(), "classes.json")))!.AsObject();
            foreach (var attr in root["attributes"]!.AsArray())
                if ((string?)attr!["id"] == "intel") attr["id"] = id;
            foreach (var cls in root["classes"]!.AsArray())
            {
                foreach (var field in new[] { "start", "growth" })
                {
                    var values = cls![field]!.AsObject();
                    if (values.ContainsKey("intel"))
                    {
                        var value = values["intel"]!.DeepClone();
                        values.Remove("intel");
                        values[id] = value;
                    }
                }
            }
            return root.ToJsonString();
        }

        private ContentPack Load(string variant)
        {
            switch (variant)
            {
                case "builtin":
                    return new ContentPack();
                case "public":
                    return new ContentFolderStore(Pub).Load();
                case "legacy":
                    File.WriteAllText(Path.Combine(Pub, "classes.json"), ClassContent("int"));
                    return new ContentFolderStore(Pub).Load();
                case "private-unrelated":
                    File.WriteAllText(Path.Combine(Priv, "world.json"), "{}");
                    break;
                case "private-legacy":
                    File.WriteAllText(Path.Combine(Priv, "classes.json"), ClassContent("int"));
                    break;
                case "private-public-legacy":
                    File.WriteAllText(Path.Combine(Pub, "classes.json"), ClassContent("int"));
                    File.WriteAllText(Path.Combine(Priv, "classes.json"), ClassContent("intel"));
                    break;
                default:
                    throw new ArgumentException(variant);
            }
            return new ContentFolderStore(Pub, Priv).Load();
        }

        [Theory]
        [InlineData("builtin", false)]
        [InlineData("public", false)]
        [InlineData("legacy", false)]
        [InlineData("private-unrelated", false)]
        [InlineData("private-legacy", false)]
        [InlineData("private-public-legacy", false)]
        [InlineData("builtin", true)]
        [InlineData("public", true)]
        [InlineData("legacy", true)]
        [InlineData("private-unrelated", true)]
        [InlineData("private-legacy", true)]
        [InlineData("private-public-legacy", true)]
        public void Normal_player_dies_with_each_content_variant(string variant, bool legacySave)
        {
            var clock = new ManualGameClock();
            var world = new GameWorld(4242, clock, 1000);
            Assert.Null(world.ApplyContent(Load(variant)));
            var catalog = ClassCatalogLive.Current;
            Assert.Equal(CharacterStats.AttrIds, catalog.Attributes.Select(a => a.Id).ToArray());
            foreach (var cls in catalog.Classes)
            {
                Assert.Contains("intel", cls.Start.Keys);
                Assert.Contains("intel", cls.Growth.Keys);
                Assert.DoesNotContain("int", cls.Start.Keys);
                Assert.DoesNotContain("int", cls.Growth.Keys);
            }

            var c = Character.CreateNew("Guest");
            c.ClassId = "mage";
            c.ClassJoined = true;
            CharacterStats.ApplyStart(c);
            var mage = catalog.FindClass("mage")!;
            Assert.Equal(mage.Start["intel"], c.Intel);
            if (variant != "builtin")
            {
                Assert.Equal(13, c.Intel);
                Assert.True(catalog.GrowthChance(mage, "intel") > 0);
            }

            var startIntel = c.StartIntel;
            c.Level = 5;
            c.Intel = startIntel + 20;
            c.MaxHp = 100;
            c.Hp = 100;
            c.GearHpBonus = 0;
            CharacterStats.EnsureHistory(c);
            c.GrowthHistory = c.GrowthHistory.Select(h => new LevelGainRecord { Level = h.Level, ClassId = "mage" }).ToList();
            catalog.DeathLevelLoss = 1;
            catalog.DeathLevelPercent = 0;
            mage.Growth["intel"] = 1;
            var growthLoss = mage.MaxGainPerLevel;

            var store = new AccountStore(Accounts);
            Assert.True(store.TryTrustedLocalLogin("Guest", out _, out var message), message);
            store.SaveCharacter(c);
            if (legacySave)
            {
                RewriteSave(saved =>
                {
                    saved["int"] = saved["Intel"]!.DeepClone();
                    saved["StartInt"] = saved["StartIntel"]!.DeepClone();
                    saved.Remove("Intel");
                    saved.Remove("StartIntel");
                });
            }

            Assert.True(store.TryTrustedLocalLogin("Guest", out var loaded, out message), message);
            Assert.Equal(startIntel + 20, loaded.Intel);
            Assert.Equal(startIntel, loaded.StartIntel);
            store.SaveCharacter(loaded);
            var rewritten = ReadSave();
            Assert.Equal(startIntel + 20, (int)rewritten["Intel"]!);
            Assert.Equal(startIntel, (int)rewritten["StartIntel"]!);
            Assert.False(rewritten.ContainsKey("int"));
            Assert.False(rewritten.ContainsKey("StartInt"));

            c = loaded;
            world.Join(c);
            Assert.DoesNotContain(c.Name, world.Admins);
            Assert.Equal(startIntel + 20, c.Intel);
            world.ExecuteText(c.Name, "enter");
            Assert.Equal(AreaKind.Dungeon, c.Area);
            var tile = world.Map[c.X, c.Y];
            tile.Monsters.Clear();
            tile.Monsters.Add(new MonsterSpawn
            {
                TemplateId = "goblin", Name = "Goblin", Hp = 1000, MaxHp = 1000,
                Atk = 10000, Def = 0, Spd = 5
            });
            var fight = world.ExecuteText(c.Name, "kill");
            var player = world.GetPlayer(c.Name)!;
            Assert.True(player.BattleId != null, Text(fight));
            var battle = world.State.Battles[player.BattleId!];
            c.Hp = 1;
            battle.FindUnit(c.Name)!.Hp = 1;

            var text = "";
            for (var i = 0; i < 20 && c.Deaths == 0; i++)
            {
                clock.Advance(1000);
                foreach (var unit in battle.Units)
                    unit.NextAttackMs = unit.IsMonster ? clock.NowMs : long.MaxValue;
                text += Text(world.TickCombat()) + "\n";
            }

            Assert.Equal(1, c.Deaths);
            Assert.Equal(4, c.Level);
            Assert.Equal(startIntel + 20 - growthLoss, c.Intel);
            Assert.Equal(AreaKind.Town, c.Area);
            Assert.Contains("You died and lost 1 level", text);
            Assert.Contains("INT -" + growthLoss, text);

            for (var i = 0; i < 10; i++)
                CharacterStats.ReverseLevel(c, new Random(i));
            Assert.Equal(startIntel, c.Intel);
        }

        [Fact]
        public void Public_content_uses_canonical_attribute_ids()
        {
            var root = JsonNode.Parse(File.ReadAllText(Path.Combine(SourceContent(), "classes.json")))!;
            Assert.Equal(CharacterStats.AttrIds,
                root["attributes"]!.AsArray().Select(a => (string)a!["id"]!).ToArray());
            foreach (var cls in root["classes"]!.AsArray())
            {
                foreach (var field in new[] { "start", "growth" })
                {
                    var values = cls![field]!.AsObject();
                    Assert.True(values.ContainsKey("intel"));
                    Assert.False(values.ContainsKey("int"));
                }
            }

            foreach (var id in new[] { "int", "intel" })
            {
                var catalog = JsonSerializer.Deserialize<ClassCatalog>(ClassContent(id),
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
                var mage = catalog.FindClass("mage")!;
                Assert.Equal(13, catalog.StartValue(mage, "int"));
                Assert.Equal(13, catalog.StartValue(mage, "intel"));
                Assert.Equal(catalog.GrowthChance(mage, "int"), catalog.GrowthChance(mage, "intel"));
                Assert.True(catalog.GrowthChance(mage, "int") > 0);
                Assert.NotNull(catalog.FindAttribute("int"));
                Assert.NotNull(catalog.FindAttribute("intel"));
            }
        }

        [Theory]
        [InlineData("int")]
        [InlineData("intel")]
        public void Reverse_level_accepts_both_ids_and_counts_an_alias_only_once(string id)
        {
            var catalog = JsonSerializer.Deserialize<ClassCatalog>(ClassContent("intel"),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
            ClassCatalogLive.Set(catalog);
            var c = Character.CreateNew("Guest");
            c.ClassId = "mage";
            CharacterStats.ApplyStart(c);
            var mage = catalog.FindClass("mage")!;
            foreach (var attr in CharacterStats.AttrIds) mage.Growth[attr] = 0;
            mage.Growth.Remove("intel");
            mage.Growth[id] = 1;
            c.Intel += 20;
            catalog.Attributes.Single(a => a.Id == "intel").Id = id;
            catalog.Attributes.Add(new AttributeDef { Id = id == "int" ? "intel" : "int" });

            var before = c.Intel;
            var snapshot = CharacterStats.Snapshot(c);
            Assert.Equal(before, snapshot["intel"]);
            CharacterStats.ReverseLevel(c, new Random(1));
            Assert.Equal(before - mage.MaxGainPerLevel, c.Intel);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Saved_character_with_both_ids_prefers_canonical_value(bool legacyFirst)
        {
            var store = new AccountStore(Accounts);
            Assert.True(store.TryTrustedLocalLogin("Guest", out var c, out var message), message);
            c.Intel = 17;
            c.StartIntel = 12;
            c.Weapon = new Item { Name = "Staff", ReqInt = 11 };
            c.Inventory.Add(new Item { Name = "Ring", ReqInt = 9 });
            store.SaveCharacter(c);

            var path = Path.Combine(Accounts, "Guest.json");
            var root = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
            var saved = root["Character"]!.AsObject();
            if (legacyFirst)
            {
                var ordered = new JsonObject { ["int"] = 3, ["startInt"] = 2 };
                foreach (var key in saved.Select(p => p.Key).ToList())
                {
                    var value = saved[key];
                    saved.Remove(key);
                    ordered[key] = value;
                }
                root["Character"] = saved = ordered;
            }
            else
            {
                saved["int"] = 3;
                saved["startInt"] = 2;
            }

            var weapon = saved["Weapon"]!.AsObject();
            weapon["ReqIntel"] = weapon["ReqInt"]!.DeepClone();
            weapon.Remove("ReqInt");
            var ring = saved["Inventory"]!.AsArray().Last()!.AsObject();
            ring["ReqIntel"] = ring["ReqInt"]!.DeepClone();
            ring.Remove("ReqInt");
            File.WriteAllText(path, root.ToJsonString());

            Assert.True(store.TryTrustedLocalLogin("Guest", out var loaded, out message), message);
            Assert.Equal(17, loaded.Intel);
            Assert.Equal(12, loaded.StartIntel);
            Assert.Equal(11, loaded.Weapon!.ReqInt);
            Assert.Equal(9, loaded.Inventory.Last().ReqInt);
        }

        private JsonObject ReadSave() =>
            JsonNode.Parse(File.ReadAllText(Path.Combine(Accounts, "Guest.json")))!["Character"]!.AsObject();

        private void RewriteSave(Action<JsonObject> change)
        {
            var path = Path.Combine(Accounts, "Guest.json");
            var root = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
            change(root["Character"]!.AsObject());
            File.WriteAllText(path, root.ToJsonString());
        }

        private static string Text(CommandResult result) =>
            string.Join("\n", result.Messages.Select(m => ColorMarkup.Strip(m.Text)));
    }
}
