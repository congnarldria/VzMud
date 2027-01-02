
using System.Text.Json;
using Game.Core;
using Game.Server;

namespace Game.Tests;

public class FirstPersonMapVisibilityTests
{
    private static GameWorld NewWorld()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "content", "world.json")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        var world = new GameWorld(907, new ManualGameClock(), 1000);
        Assert.Null(world.ApplyContent(new ContentFolderStore(Path.Combine(dir!.FullName, "content")).Load()));
        return world;
    }

    private sealed class Scene
    {
        public GameWorld World = NewWorld();
        public Character Viewer = Character.CreateNew("Viewer");
        public Character Stranger = Character.CreateNew("Stranger");
        public Character Friend = Character.CreateNew("Friend");

        public Scene()
        {
            World.Join(Viewer);
            foreach (var (name, ch) in new[] { ("Viewer", Viewer), ("Stranger", Stranger), ("Friend", Friend) })
            {
                if (name != "Viewer") World.Join(ch);
                World.ExecuteText(name, "enter");
            }
            Viewer.X = 1;
            Viewer.Y = 1;
            Viewer.Facing = Direction.East;
            Stranger.X = 1; Stranger.Y = 1;
            Friend.X = 1; Friend.Y = 1;

            World.ExecuteText("Viewer", "party invite Friend");
            World.ExecuteText("Friend", "party accept");
            Viewer.X = 1; Viewer.Y = 1;
            Viewer.Facing = Direction.East;

            for (var y = 0; y < World.Map.Height; y++)
            {
                for (var x = 0; x < World.Map.Width; x++)
                {
                    if (!World.Map.Walkable(x, y)) continue;
                    var t = World.Map[x, y];
                    t.Monsters.Clear();
                    t.Npcs.Clear();
                    t.Chests.Clear();
                    t.Corpses.Clear();
                    t.GroundItems.Clear();
                    t.GroundGold = 0;
                    t.TileEffects.Clear();
                    t.Monsters.Add(new MonsterSpawn { TemplateId = "goblin", Name = "Goblin", Hp = 10, MaxHp = 10 });
                    t.Npcs.Add(new MonsterSpawn { TemplateId = "guide", Name = "Guide", Kind = "npc", Hp = 10, MaxHp = 10 });
                    t.Chests.Add(new Chest { Id = "chest", Name = "Chest" });
                    t.GroundItems.Add(new Item { Name = "Potion", ShortId = "potion" });
                    t.GroundGold = 5;
                    var corpse = new Corpse { TemplateId = "goblin", Name = "Goblin", Gold = 2 };
                    t.Corpses.Add(corpse);
                }
            }
        }

        public (int X, int Y) WorldPos(FirstPersonCell cell)
        {
            Directions.Offset(Viewer.Facing, out var fx, out var fy);
            Directions.Offset(Directions.TurnRight(Viewer.Facing), out var rx, out var ry);
            return (Viewer.X + fx * cell.Depth + rx * cell.Lateral, Viewer.Y + fy * cell.Depth + ry * cell.Lateral);
        }

        public int Compare()
        {
            var map = World.BuildSnapshot("Viewer");
            var play = World.BuildPlayContext("Viewer");
            ((IWebEntityWorld)World).AttachWebEntities("Viewer", play);
            var view = play.FirstPerson!;
            var distant = 0;
            foreach (var cell in view.Cells)
            {
                var (x, y) = WorldPos(cell);
                if (x == Viewer.X && y == Viewer.Y) continue;
                distant++;
                var tile = map.Tiles.First(t => t.X == x && t.Y == y);
                int Count(string type) => cell.Markers.Count(m => m.Type == type);
                var where = "tile (" + x + "," + y + ")";

                Assert.True(tile.MonsterCount == Count("monster"), where + " monsters: map " + tile.MonsterCount + ", first-person " + Count("monster"));
                Assert.True(tile.NpcCount == Count("npc"), where + " npcs: map " + tile.NpcCount + ", first-person " + Count("npc"));
                Assert.True(tile.ChestCount == Count("chest"), where + " chests: map " + tile.ChestCount + ", first-person " + Count("chest"));

                var stranger = Count("player") > 0 && cell.Markers.Any(m => m.Type == "player" && m.Label == "Stranger");
                var friend = cell.Markers.Any(m => m.Type == "player" && m.Label == "Friend");
                Assert.True(tile.PlayerCount == (stranger ? 1 : 0), where + " players");
                Assert.True(tile.PartyCount == (friend ? 1 : 0), where + " party");

                Assert.True(tile.HasLoot == (Count("item") > 0 || Count("gold") > 0 || Count("corpse") > 0), where + " loot");
                Assert.Equal(tile.VisibleStates.Count, Count("trap"));

                var shown = new HashSet<string>(cell.Markers.Where(m => m.Ref.Length > 0).Select(m => m.Ref));
                foreach (var reference in shown)
                    Assert.Contains(play.ContextEntities, e => e.Ref == reference);
            }
            Assert.True(distant > 0);
            return distant;
        }
    }

    private static void PlaceOthers(Scene s, int x, int y)
    {
        s.Stranger.X = x; s.Stranger.Y = y;
        s.Friend.X = x; s.Friend.Y = y;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    public void Distant_entities_match_the_map_for_each_sensing_level(int level)
    {
        var s = new Scene();
        s.Viewer.SkillLevels["beast-sense"] = level;
        s.Viewer.SkillLevels["treasure-nose"] = level;
        s.Viewer.SkillLevels["far-sense"] = level;
        foreach (var x in new[] { 2, 3, 4, 5 })
        {
            PlaceOthers(s, x, 1);
            s.Compare();
        }

        // Own tile still shows everything.
        PlaceOthers(s, 1, 1);
        var own = s.World.BuildFirstPersonView("Viewer").Cells.Single(c => c.Depth == 0 && c.Lateral == 0);
        foreach (var type in new[] { "monster", "npc", "chest", "item", "gold", "corpse", "player" })
            Assert.Contains(own.Markers, m => m.Type == type);
    }

    [Fact]
    public void Without_sensing_distant_entities_are_hidden_except_party_members()
    {
        var s = new Scene();
        PlaceOthers(s, 2, 1);
        var view = s.World.BuildFirstPersonView("Viewer");
        var ahead = view.Cells.Single(c => c.Depth == 1 && c.Lateral == 0);
        Assert.DoesNotContain(ahead.Markers, m => m.Type == "monster" || m.Type == "npc" || m.Type == "chest" ||
                                                  m.Type == "item" || m.Type == "gold" || m.Type == "corpse");
        Assert.Contains(ahead.Markers, m => m.Type == "player" && m.Label == "Friend");
        Assert.DoesNotContain(ahead.Markers, m => m.Type == "player" && m.Label == "Stranger");

        var play = s.World.BuildPlayContext("Viewer");
        ((IWebEntityWorld)s.World).AttachWebEntities("Viewer", play);
        var json = JsonSerializer.Serialize(play.FirstPerson);
        Assert.DoesNotContain("Stranger", json);
    }

    [Fact]
    public void Fog_reveal_and_unexplored_tiles_match_the_map()
    {
        var s = new Scene();
        PlaceOthers(s, 2, 1);
        s.Viewer.SkillLevels["beast-sense"] = 4;
        s.Viewer.SkillLevels["treasure-nose"] = 4;
        s.Viewer.SkillLevels["far-sense"] = 4;

        s.World.Map[2, 1].TileEffects.Add(new ActiveTileEffect { SkillId = "fog", ExpiresAtMs = long.MaxValue });
        s.Compare();
        Assert.DoesNotContain(s.World.BuildFirstPersonView("Viewer").Cells.Single(c => c.Depth == 1 && c.Lateral == 0).Markers,
            m => m.Type == "monster");

        s.World.Content.World.MapRevealMaps = new List<string> { "town", "arena", "dungeon:1" };
        s.Compare();

        // Previously visited tiles become part of the known map, as on the map itself.
        s.Viewer.X = 4;
        s.World.BuildSnapshot("Viewer");
        s.Viewer.X = 1;
        s.Compare();

        s.World.Map[2, 1].TileEffects.Clear();
        s.Compare();
        Assert.Contains(s.World.BuildFirstPersonView("Viewer").Cells.Single(c => c.Depth == 1 && c.Lateral == 0).Markers,
            m => m.Type == "monster");
    }
}
