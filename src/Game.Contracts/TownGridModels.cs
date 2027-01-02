using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Core
{
    public sealed class TownDistrictDef
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string ZhName { get; set; } = "";
        public string Description { get; set; } = "";
        public string ZhDescription { get; set; } = "";
    }

    public sealed class TownLegendEntry
    {
        public string TileType { get; set; } = "street";
        public string District { get; set; } = "market";
        public bool Walkable { get; set; } = true;
        public string? LandmarkId { get; set; }
        public string? BuildingId { get; set; }
        public string Name { get; set; } = "";
        public string ZhName { get; set; } = "";
    }

    public sealed class TownLandmarkDef
    {
        public string Id { get; set; } = "";
        public string TownRoom { get; set; } = "Square";
        public string? BuildingId { get; set; }
        public string Name { get; set; } = "";
        public string ZhName { get; set; } = "";
        public string District { get; set; } = "market";
        public string MapId { get; set; } = MapIds.Town;
        public int X { get; set; }
        public int Y { get; set; }
        public int? OutsideX { get; set; }
        public int? OutsideY { get; set; }
        public string? DoorDir { get; set; }
        public string? OutsideFacing { get; set; }
        public List<string> Aliases { get; set; } = new List<string>();
        public string SceneStyle { get; set; } = "city";
    }

    public sealed class TownTileObject
    {
        public int X { get; set; }
        public int Y { get; set; }
        public string TileType { get; set; } = "";
        public string PropType { get; set; } = "";
        public string Name { get; set; } = "";
        public string ZhName { get; set; } = "";
        public bool Passable { get; set; } = true;
    }

    public sealed class TownInteriorNpcHome
    {
        public string PlacementId { get; set; } = "";
        public int X { get; set; }
        public int Y { get; set; }
    }

    public sealed class TownInteriorDef
    {
        public string Id { get; set; } = "";
        public string MapId { get; set; } = "";
        public string TownRoom { get; set; } = "Square";
        public string BuildingId { get; set; } = "";
        public string Name { get; set; } = "";
        public string ZhName { get; set; } = "";
        public string SceneStyle { get; set; } = "interior";
        public string Description { get; set; } = "";
        public string ZhDescription { get; set; } = "";
        public List<string> Rows { get; set; } = new List<string>();
        public int ExitX { get; set; }
        public int ExitY { get; set; }
        public string ExitDir { get; set; } = "s";
        public string EnterFacing { get; set; } = "n";
        public int OutsideX { get; set; }
        public int OutsideY { get; set; }
        public string OutsideFacing { get; set; } = "s";
        public List<TownTileObject> Objects { get; set; } = new List<TownTileObject>();
        public List<TownInteriorNpcHome> NpcHomes { get; set; } = new List<TownInteriorNpcHome>();
    }

    public sealed class DoorPortal
    {
        public string TargetMapId { get; set; } = "";
        public int TargetX { get; set; }
        public int TargetY { get; set; }
        public Direction TargetFacing { get; set; } = Direction.North;
        public string BuildingId { get; set; } = "";
        public string Name { get; set; } = "";
        public string ZhName { get; set; } = "";
        public bool IsExit { get; set; }
    }

    public sealed class TownGridData
    {
        public int Version { get; set; } = 1;
        public int Width { get; set; } = 24;
        public int Height { get; set; } = 24;
        public int StartX { get; set; } = 10;
        public int StartY { get; set; } = 11;
        public List<string> Rows { get; set; } = new List<string>();
        public Dictionary<string, TownDistrictDef> Districts { get; set; } =
            new Dictionary<string, TownDistrictDef>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, TownLegendEntry> Legend { get; set; } =
            new Dictionary<string, TownLegendEntry>(StringComparer.Ordinal);
        public Dictionary<string, TownLandmarkDef> Landmarks { get; set; } =
            new Dictionary<string, TownLandmarkDef>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, TownInteriorDef> Interiors { get; set; } =
            new Dictionary<string, TownInteriorDef>(StringComparer.OrdinalIgnoreCase);

        public static TownRoom ParseTownRoom(string? name)
        {
            if (string.IsNullOrWhiteSpace(name)) return TownRoom.Square;
            if (Enum.TryParse<TownRoom>(name.Trim(), true, out var parsed)) return parsed;
            switch (name.Trim().ToLowerInvariant())
            {
                case "gate": return TownRoom.DungeonGate;
                default: return TownRoom.Square;
            }
        }

        public static Direction ParseDirection(string? dir, Direction fallback = Direction.North)
        {
            switch ((dir ?? "").Trim().ToLowerInvariant())
            {
                case "n": case "north": return Direction.North;
                case "s": case "south": return Direction.South;
                case "e": case "east": return Direction.East;
                case "w": case "west": return Direction.West;
                default: return fallback;
            }
        }

        public TownLandmarkDef? FindLandmarkByTownRoom(TownRoom room)
        {
            foreach (var lm in Landmarks.Values)
            {
                if (ParseTownRoom(lm.TownRoom) == room &&
                    (lm.Id.Equals(room.ToString(), StringComparison.OrdinalIgnoreCase) ||
                     (room == TownRoom.DungeonGate && lm.Id.Equals("gate", StringComparison.OrdinalIgnoreCase))))
                {
                    return lm;
                }
            }
            foreach (var lm in Landmarks.Values)
            {
                if (ParseTownRoom(lm.TownRoom) == room) return lm;
            }
            return null;
        }

        public TownInteriorDef? FindInteriorByMapId(string? mapId)
        {
            if (string.IsNullOrWhiteSpace(mapId)) return null;
            foreach (var it in Interiors.Values)
            {
                if (string.Equals(it.MapId, mapId, StringComparison.OrdinalIgnoreCase)) return it;
            }
            return null;
        }

        public static TownGridData CreateDefault()
        {
            var data = new TownGridData { Version = 1, Width = 24, Height = 24, StartX = 10, StartY = 11 };
            data.Rows = new List<string>
            {
                "########################",
                "#rrrrrrrrrr.ttttttttttt#",
                "#rHHHrCCCr..PPPPtBBBBBt#",
                "#rHHHrCCCr..PPPPtBBBBBt#",
                "#rHHHrCCCr..PPPPtBBBBBt#",
                "#rrrrrrrrrr.ttttttttttt#",
                "#gggggTTTT..mmmFFFggggg#",
                "#gggggTTTT..mmmFFFggggg#",
                "#gWWWgTTTT..mmmFFFggggg#",
                "#gWWWg,,,...,,,,..ggggg#",
                "#gWWWg,,,,,,,,,,..ggggg#",
                "#ggggg,,,,S,,,,........G",
                "#ggggg,,,,,,,,,,..ggggg#",
                "#ggggg,,,...,,,,..ggggg#",
                "#;;;;;EEE..a....gMMMggg#",
                "#;;;;;EEE..a....gMMMggg#",
                "#;;;;;EEE..a....gMMMggg#",
                "#;;;;;aaaa.aaaaaaaaaaaa#",
                "#;;;;;aaaAAAAAaaRRRRaaa#",
                "#;;K;;aaaAAAAAaaRRRRaaa#",
                "#;;;;;aaaAAAAAaaRRRRaaa#",
                "#;;;;;aaaAAAAAaaaaaaaaa#",
                "#;;;;;aaaaaaaaaaaaaaaaa#",
                "########################",
            };
            data.Districts["market"] = new TownDistrictDef { Id = "market", Name = "Market Plaza", ZhName = "市集廣場", Description = "Wide flagstones hum with merchants' calls, lantern light, and the gentle rush of the central spring.", ZhDescription = "寬闊的石板路上商販叫賣聲不斷，燈火映照著中央石泉的潺潺水聲。" };
            data.Districts["temple"] = new TownDistrictDef { Id = "temple", Name = "Temple Quarter", ZhName = "神殿區", Description = "Pale limestone paving leads beneath carved arches scented with cedar incense and distant lute strings.", ZhDescription = "淡色石灰岩步道穿過雕花拱門，空氣裡飄著雪松薰香與遠方的魯特琴聲。" };
            data.Districts["guild"] = new TownDistrictDef { Id = "guild", Name = "Guild District", ZhName = "公會區", Description = "Pennants of the martial and arcane orders snap above broad avenues lined with training yards and tall spires.", ZhDescription = "戰士與奧術公會的旗幟在寬敞大道上方飄揚，兩旁是演武場與高聳石塔。" };
            data.Districts["arena"] = new TownDistrictDef { Id = "arena", Name = "Arena Quarter", ZhName = "競技場區", Description = "Cheerful shouts and the clatter of practice blades echo down the sanded promenade toward the fighting ring.", ZhDescription = "喝采聲與木劍交擊的清脆聲響沿著鋪沙大道迴盪，一路通往競技場。" };
            data.Districts["gate"] = new TownDistrictDef { Id = "gate", Name = "East Gate", ZhName = "東城門區", Description = "Heavy iron-bound watchtowers guard the eastern road where torchlit stairs descend into the dungeon.", ZhDescription = "鐵皮加固的哨塔守衛著東門大道，火把照亮的石階從這裡一路通往地城深處。" };
            data.Districts["residential"] = new TownDistrictDef { Id = "residential", Name = "Residential Quarter", ZhName = "住宅區", Description = "Timber-framed cottages with warm shuttered windows and hanging herb bundles line the quiet northern lanes.", ZhDescription = "安靜的北區巷弄兩旁是木造小屋，窗扉透出暖光，屋簷下掛著成束乾燥藥草。" };
            data.Districts["alley"] = new TownDistrictDef { Id = "alley", Name = "Shadow Lane", ZhName = "暗影小巷", Description = "Narrow damp flagstones wind between leaning eaves, chalk marks, and rusted rainpipes in the southwestern shadows.", ZhDescription = "狹窄潮濕的石板路在西南角的斜簷、粉筆暗號與生鏽排水管之間曲折延伸。" };
            data.Legend["#"] = new TownLegendEntry { TileType = "wall", District = "gate", Walkable = false, LandmarkId = null, BuildingId = null, Name = "City Wall", ZhName = "城牆" };
            data.Legend["."] = new TownLegendEntry { TileType = "street", District = "market", Walkable = true, LandmarkId = null, BuildingId = null, Name = "Main Avenue", ZhName = "主幹大道" };
            data.Legend[","] = new TownLegendEntry { TileType = "plaza", District = "market", Walkable = true, LandmarkId = null, BuildingId = null, Name = "Market Plaza", ZhName = "市集廣場" };
            data.Legend["m"] = new TownLegendEntry { TileType = "street", District = "market", Walkable = true, LandmarkId = null, BuildingId = null, Name = "Market Street", ZhName = "市集街道" };
            data.Legend["r"] = new TownLegendEntry { TileType = "street", District = "residential", Walkable = true, LandmarkId = null, BuildingId = null, Name = "Residential Lane", ZhName = "住宅小路" };
            data.Legend["t"] = new TownLegendEntry { TileType = "street", District = "temple", Walkable = true, LandmarkId = null, BuildingId = null, Name = "Temple Walk", ZhName = "神殿步道" };
            data.Legend["g"] = new TownLegendEntry { TileType = "street", District = "guild", Walkable = true, LandmarkId = null, BuildingId = null, Name = "Guild Avenue", ZhName = "公會大道" };
            data.Legend["a"] = new TownLegendEntry { TileType = "street", District = "arena", Walkable = true, LandmarkId = null, BuildingId = null, Name = "Arena Promenade", ZhName = "競技場大道" };
            data.Legend[";"] = new TownLegendEntry { TileType = "alley", District = "alley", Walkable = true, LandmarkId = null, BuildingId = null, Name = "Shadow Lane", ZhName = "暗影小巷" };
            data.Legend["S"] = new TownLegendEntry { TileType = "plaza", District = "market", Walkable = true, LandmarkId = "square", BuildingId = null, Name = "Town Square", ZhName = "城鎮廣場" };
            data.Legend["G"] = new TownLegendEntry { TileType = "stairs", District = "gate", Walkable = true, LandmarkId = "gate", BuildingId = null, Name = "Dungeon Gate", ZhName = "地城入口" };
            data.Legend["K"] = new TownLegendEntry { TileType = "alley", District = "alley", Walkable = true, LandmarkId = "alley", BuildingId = null, Name = "Shadow Alley", ZhName = "暗影小巷" };
            data.Legend["T"] = new TownLegendEntry { TileType = "building", District = "market", Walkable = false, LandmarkId = null, BuildingId = "tavern", Name = "Tavern", ZhName = "旅人酒館" };
            data.Legend["P"] = new TownLegendEntry { TileType = "building", District = "temple", Walkable = false, LandmarkId = null, BuildingId = "temple", Name = "Sunlit Temple", ZhName = "晨光神殿" };
            data.Legend["B"] = new TownLegendEntry { TileType = "building", District = "temple", Walkable = false, LandmarkId = null, BuildingId = "stage", Name = "Minstrels' Stage", ZhName = "吟遊舞台" };
            data.Legend["W"] = new TownLegendEntry { TileType = "building", District = "guild", Walkable = false, LandmarkId = null, BuildingId = "hall", Name = "Warriors' Hall", ZhName = "戰士大廳" };
            data.Legend["F"] = new TownLegendEntry { TileType = "building", District = "market", Walkable = false, LandmarkId = null, BuildingId = "smithy", Name = "Ironspark Smithy", ZhName = "鐵火鍛造鋪" };
            data.Legend["M"] = new TownLegendEntry { TileType = "building", District = "guild", Walkable = false, LandmarkId = null, BuildingId = "tower", Name = "Arcane Tower", ZhName = "奧術高塔" };
            data.Legend["A"] = new TownLegendEntry { TileType = "building", District = "arena", Walkable = false, LandmarkId = null, BuildingId = "arena", Name = "Arena", ZhName = "競技場" };
            data.Legend["R"] = new TownLegendEntry { TileType = "building", District = "arena", Walkable = false, LandmarkId = null, BuildingId = "lodge", Name = "Hunters' Lodge", ZhName = "獵人木屋" };
            data.Legend["E"] = new TownLegendEntry { TileType = "building", District = "market", Walkable = false, LandmarkId = null, BuildingId = "bakery", Name = "Golden Crust Bakery", ZhName = "金殼麵包坊" };
            data.Legend["H"] = new TownLegendEntry { TileType = "building", District = "residential", Walkable = false, LandmarkId = null, BuildingId = "herbalist", Name = "Moonleaf Herbalist", ZhName = "月葉藥草鋪" };
            data.Legend["C"] = new TownLegendEntry { TileType = "building", District = "residential", Walkable = false, LandmarkId = null, BuildingId = "cottage", Name = "Lanternmaker's Cottage", ZhName = "提燈匠小屋" };
            data.Landmarks["square"] = new TownLandmarkDef { Id = "square", TownRoom = "Square", BuildingId = null, Name = "Town Square", ZhName = "城鎮廣場", District = "market", MapId = "town", X = 10, Y = 11, OutsideX = null, OutsideY = null, DoorDir = null, OutsideFacing = null, SceneStyle = "city", Aliases = new List<string> { "square", "plaza", "spring", "center", "fountain", "廣場", "石泉" } };
            data.Landmarks["gate"] = new TownLandmarkDef { Id = "gate", TownRoom = "DungeonGate", BuildingId = null, Name = "Dungeon Gate", ZhName = "地城入口", District = "gate", MapId = "town", X = 23, Y = 11, OutsideX = null, OutsideY = null, DoorDir = null, OutsideFacing = null, SceneStyle = "city", Aliases = new List<string> { "gate", "dungeon", "eastgate", "地城", "入口", "東門" } };
            data.Landmarks["alley"] = new TownLandmarkDef { Id = "alley", TownRoom = "Alley", BuildingId = null, Name = "Shadow Alley", ZhName = "暗影小巷", District = "alley", MapId = "town", X = 3, Y = 19, OutsideX = null, OutsideY = null, DoorDir = null, OutsideFacing = null, SceneStyle = "city", Aliases = new List<string> { "alley", "shadow", "rogue", "小巷", "暗影" } };
            data.Landmarks["tavern"] = new TownLandmarkDef { Id = "tavern", TownRoom = "Tavern", BuildingId = "tavern", Name = "Tavern", ZhName = "旅人酒館", District = "market", MapId = "town:tavern", X = 2, Y = 3, OutsideX = 8, OutsideY = 9, DoorDir = "n", OutsideFacing = "s", SceneStyle = "interior", Aliases = new List<string> { "tavern", "inn", "pub", "shop", "bar", "酒館", "旅店" } };
            data.Landmarks["temple"] = new TownLandmarkDef { Id = "temple", TownRoom = "Temple", BuildingId = "temple", Name = "Sunlit Temple", ZhName = "晨光神殿", District = "temple", MapId = "town:temple", X = 2, Y = 3, OutsideX = 14, OutsideY = 5, DoorDir = "n", OutsideFacing = "s", SceneStyle = "interior", Aliases = new List<string> { "temple", "church", "cleric", "shrine", "神殿", "晨光" } };
            data.Landmarks["stage"] = new TownLandmarkDef { Id = "stage", TownRoom = "Stage", BuildingId = "stage", Name = "Minstrels' Stage", ZhName = "吟遊舞台", District = "temple", MapId = "town:stage", X = 3, Y = 3, OutsideX = 19, OutsideY = 5, DoorDir = "n", OutsideFacing = "s", SceneStyle = "interior", Aliases = new List<string> { "stage", "bard", "minstrel", "theater", "舞台", "吟遊" } };
            data.Landmarks["hall"] = new TownLandmarkDef { Id = "hall", TownRoom = "Hall", BuildingId = "hall", Name = "Warriors' Hall", ZhName = "戰士大廳", District = "guild", MapId = "town:hall", X = 3, Y = 2, OutsideX = 5, OutsideY = 9, DoorDir = "w", OutsideFacing = "e", SceneStyle = "interior", Aliases = new List<string> { "hall", "warriors", "warrior", "guild", "戰士", "大廳" } };
            data.Landmarks["smithy"] = new TownLandmarkDef { Id = "smithy", TownRoom = "Square", BuildingId = "smithy", Name = "Ironspark Smithy", ZhName = "鐵火鍛造鋪", District = "market", MapId = "town:smithy", X = 2, Y = 3, OutsideX = 16, OutsideY = 9, DoorDir = "n", OutsideFacing = "s", SceneStyle = "interior", Aliases = new List<string> { "smithy", "forge", "blacksmith", "anvil", "鐵匠", "鍛造" } };
            data.Landmarks["tower"] = new TownLandmarkDef { Id = "tower", TownRoom = "Tower", BuildingId = "tower", Name = "Arcane Tower", ZhName = "奧術高塔", District = "guild", MapId = "town:tower", X = 2, Y = 1, OutsideX = 18, OutsideY = 13, DoorDir = "s", OutsideFacing = "n", SceneStyle = "interior", Aliases = new List<string> { "tower", "arcane", "mage", "wizard", "高塔", "奧術" } };
            data.Landmarks["arena"] = new TownLandmarkDef { Id = "arena", TownRoom = "Arena", BuildingId = "arena", Name = "Arena", ZhName = "競技場", District = "arena", MapId = "arena", X = 3, Y = 1, OutsideX = 11, OutsideY = 17, DoorDir = "s", OutsideFacing = "n", SceneStyle = "arena", Aliases = new List<string> { "arena", "ring", "duel", "pvp", "競技場", "擂台" } };
            data.Landmarks["lodge"] = new TownLandmarkDef { Id = "lodge", TownRoom = "Lodge", BuildingId = "lodge", Name = "Hunters' Lodge", ZhName = "獵人木屋", District = "arena", MapId = "town:lodge", X = 2, Y = 1, OutsideX = 17, OutsideY = 17, DoorDir = "s", OutsideFacing = "n", SceneStyle = "interior", Aliases = new List<string> { "lodge", "hunter", "hunters", "ranger", "獵人", "木屋" } };
            data.Landmarks["bakery"] = new TownLandmarkDef { Id = "bakery", TownRoom = "Square", BuildingId = "bakery", Name = "Golden Crust Bakery", ZhName = "金殼麵包坊", District = "market", MapId = "town:bakery", X = 2, Y = 1, OutsideX = 7, OutsideY = 13, DoorDir = "s", OutsideFacing = "n", SceneStyle = "interior", Aliases = new List<string> { "bakery", "bread", "baker", "麵包坊", "麵包" } };
            data.Landmarks["herbalist"] = new TownLandmarkDef { Id = "herbalist", TownRoom = "Square", BuildingId = "herbalist", Name = "Moonleaf Herbalist", ZhName = "月葉藥草鋪", District = "residential", MapId = "town:herbalist", X = 2, Y = 3, OutsideX = 3, OutsideY = 5, DoorDir = "n", OutsideFacing = "s", SceneStyle = "interior", Aliases = new List<string> { "herbalist", "herbs", "apothecary", "藥草", "藥草鋪" } };
            data.Landmarks["cottage"] = new TownLandmarkDef { Id = "cottage", TownRoom = "Square", BuildingId = "cottage", Name = "Lanternmaker's Cottage", ZhName = "提燈匠小屋", District = "residential", MapId = "town:cottage", X = 2, Y = 3, OutsideX = 7, OutsideY = 5, DoorDir = "n", OutsideFacing = "s", SceneStyle = "interior", Aliases = new List<string> { "cottage", "lantern", "house", "小屋", "提燈" } };
            data.Interiors["tavern"] = new TownInteriorDef { Id = "tavern", MapId = "town:tavern", TownRoom = "Tavern", BuildingId = "tavern", Name = "Tavern", ZhName = "旅人酒館", SceneStyle = "interior", Description = "Warm hearthfire dances beneath oak beams. Travelers trade rumours over carved wooden tables while mugs gleam behind the long oak counter.", ZhDescription = "溫暖的爐火在橡木橫樑下躍動，旅人們圍著木桌交換傳聞，長吧檯後方整齊排列著發亮的酒杯。", Rows = new List<string> { "######", "#....#", "#....#", "#....#", "######" }, ExitX = 2, ExitY = 3, ExitDir = "s", EnterFacing = "n", OutsideX = 8, OutsideY = 9, OutsideFacing = "s", Objects = new List<TownTileObject> { new TownTileObject { X = 1, Y = 1, TileType = "hearth", PropType = "hearth", Name = "Stone Hearth", ZhName = "石造壁爐", Passable = true }, new TownTileObject { X = 3, Y = 1, TileType = "counter", PropType = "counter", Name = "Oak Bar Counter", ZhName = "橡木吧檯", Passable = true }, new TownTileObject { X = 4, Y = 2, TileType = "table", PropType = "table", Name = "Travelers' Table", ZhName = "旅人木桌", Passable = true } }, NpcHomes = new List<TownInteriorNpcHome> { new TownInteriorNpcHome { PlacementId = "ambient-barkeep", X = 3, Y = 1 }, new TownInteriorNpcHome { PlacementId = "ambient-scout", X = 4, Y = 2 } } };
            data.Interiors["temple"] = new TownInteriorDef { Id = "temple", MapId = "town:temple", TownRoom = "Temple", BuildingId = "temple", Name = "Sunlit Temple", ZhName = "晨光神殿", SceneStyle = "interior", Description = "Amber shafts of light pour through tall stained glass onto neat rows of pews and a white stone altar fragrant with incense.", ZhDescription = "琥珀色的陽光穿過高聳彩繪玻璃，灑在整齊的長椅與飄著薰香的白石祭壇上。", Rows = new List<string> { "######", "#....#", "#....#", "#....#", "######" }, ExitX = 2, ExitY = 3, ExitDir = "s", EnterFacing = "n", OutsideX = 14, OutsideY = 5, OutsideFacing = "s", Objects = new List<TownTileObject> { new TownTileObject { X = 2, Y = 1, TileType = "altar", PropType = "altar", Name = "Sunlit Altar", ZhName = "晨光祭壇", Passable = true }, new TownTileObject { X = 1, Y = 2, TileType = "pews", PropType = "pews", Name = "Timber Pews", ZhName = "木製長椅", Passable = true }, new TownTileObject { X = 4, Y = 2, TileType = "pews", PropType = "pews", Name = "Timber Pews", ZhName = "木製長椅", Passable = true } }, NpcHomes = new List<TownInteriorNpcHome> { new TownInteriorNpcHome { PlacementId = "trainer-cleric", X = 2, Y = 1 } } };
            data.Interiors["stage"] = new TownInteriorDef { Id = "stage", MapId = "town:stage", TownRoom = "Stage", BuildingId = "stage", Name = "Minstrels' Stage", ZhName = "吟遊舞台", SceneStyle = "interior", Description = "Paper lanterns sway above a raised cedar stage surrounded by benches where bards tune lutes and swap ballads.", ZhDescription = "紙燈籠在架高的雪松木舞台上方輕輕搖曳，周圍長椅上吟遊詩人們正調著魯特琴弦、交換歌謠。", Rows = new List<string> { "#######", "#.....#", "#.....#", "#.....#", "#######" }, ExitX = 3, ExitY = 3, ExitDir = "s", EnterFacing = "n", OutsideX = 19, OutsideY = 5, OutsideFacing = "s", Objects = new List<TownTileObject> { new TownTileObject { X = 3, Y = 1, TileType = "stage", PropType = "stage", Name = "Cedar Stage", ZhName = "雪松舞台", Passable = true } }, NpcHomes = new List<TownInteriorNpcHome> { new TownInteriorNpcHome { PlacementId = "trainer-bard", X = 3, Y = 1 }, new TownInteriorNpcHome { PlacementId = "ambient-traveler", X = 1, Y = 2 } } };
            data.Interiors["hall"] = new TownInteriorDef { Id = "hall", MapId = "town:hall", TownRoom = "Hall", BuildingId = "hall", Name = "Warriors' Hall", ZhName = "戰士大廳", SceneStyle = "interior", Description = "Banners hang over polished weapon racks, scarred shields, and straw practice dummies in the sturdy stone hall.", ZhDescription = "旗幟高掛在厚實石廳上方，兩旁是擦亮的兵器架、滿是戰痕的盾牌與稻草演武人偶。", Rows = new List<string> { "#####", "#...#", "#...#", "#...#", "#####" }, ExitX = 3, ExitY = 2, ExitDir = "e", EnterFacing = "w", OutsideX = 5, OutsideY = 9, OutsideFacing = "e", Objects = new List<TownTileObject> { new TownTileObject { X = 1, Y = 1, TileType = "rack", PropType = "weaponrack", Name = "Weapon Rack", ZhName = "兵器架", Passable = true }, new TownTileObject { X = 1, Y = 3, TileType = "dummy", PropType = "dummy", Name = "Training Dummy", ZhName = "演武木偶", Passable = true } }, NpcHomes = new List<TownInteriorNpcHome> { new TownInteriorNpcHome { PlacementId = "trainer-warrior", X = 2, Y = 2 } } };
            data.Interiors["smithy"] = new TownInteriorDef { Id = "smithy", MapId = "town:smithy", TownRoom = "Square", BuildingId = "smithy", Name = "Ironspark Smithy", ZhName = "鐵火鍛造鋪", SceneStyle = "interior", Description = "A roaring coal forge bathes the stone floor in orange light beside a heavy iron anvil, quench trough, and racks of tempered steel.", ZhDescription = "熊熊燃燒的炭爐將橘紅火光灑滿石地，一旁是厚重的鐵砧、淬火水槽與整排精鋼兵器。", Rows = new List<string> { "#####", "#...#", "#...#", "#...#", "#####" }, ExitX = 2, ExitY = 3, ExitDir = "s", EnterFacing = "n", OutsideX = 16, OutsideY = 9, OutsideFacing = "s", Objects = new List<TownTileObject> { new TownTileObject { X = 1, Y = 1, TileType = "hearth", PropType = "forgeglow", Name = "Coal Forge", ZhName = "鍛造炭爐", Passable = true }, new TownTileObject { X = 3, Y = 1, TileType = "counter", PropType = "weaponrack", Name = "Iron Anvil & Rack", ZhName = "鐵砧與兵器架", Passable = true } }, NpcHomes = new List<TownInteriorNpcHome> {  } };
            data.Interiors["tower"] = new TownInteriorDef { Id = "tower", MapId = "town:tower", TownRoom = "Tower", BuildingId = "tower", Name = "Arcane Tower", ZhName = "奧術高塔", SceneStyle = "interior", Description = "Curved bookshelves climb toward a brass astrolabe while glass alembics and flickering tallow candles encircle a rune-etched floor.", ZhDescription = "弧形書架一路攀向黃銅星盤，玻璃蒸餾器與搖曳的燭火環繞著刻滿符文的石地。", Rows = new List<string> { "#####", "#...#", "#...#", "#...#", "#####" }, ExitX = 2, ExitY = 1, ExitDir = "n", EnterFacing = "s", OutsideX = 18, OutsideY = 13, OutsideFacing = "n", Objects = new List<TownTileObject> { new TownTileObject { X = 2, Y = 3, TileType = "altar", PropType = "astrolabe", Name = "Brass Astrolabe", ZhName = "黃銅星盤", Passable = true }, new TownTileObject { X = 1, Y = 2, TileType = "bookshelf", PropType = "bookshelves", Name = "Arcane Bookshelves", ZhName = "奧術書架", Passable = true } }, NpcHomes = new List<TownInteriorNpcHome> { new TownInteriorNpcHome { PlacementId = "trainer-mage", X = 2, Y = 3 } } };
            data.Interiors["arena"] = new TownInteriorDef { Id = "arena", MapId = "arena", TownRoom = "Arena", BuildingId = "arena", Name = "Arena", ZhName = "競技場", SceneStyle = "arena", Description = "Bright sand fills the open-air fighting ring encircled by tiered timber stands and fluttering cloth pennants.", ZhDescription = "明亮的細沙鋪滿露天擂台，四周是階梯狀木造看台與迎風飄揚的布質三角旗。", Rows = new List<string> { "#######", "#.....#", "#.....#", "#.....#", "#.....#", "#######" }, ExitX = 3, ExitY = 1, ExitDir = "n", EnterFacing = "s", OutsideX = 11, OutsideY = 17, OutsideFacing = "n", Objects = new List<TownTileObject> { new TownTileObject { X = 3, Y = 3, TileType = "sand", PropType = "sand", Name = "Fighting Ring", ZhName = "競技擂台", Passable = true } }, NpcHomes = new List<TownInteriorNpcHome> { new TownInteriorNpcHome { PlacementId = "ambient-spectator", X = 1, Y = 2 }, new TownInteriorNpcHome { PlacementId = "ambient-duelist", X = 5, Y = 2 } } };
            data.Interiors["lodge"] = new TownInteriorDef { Id = "lodge", MapId = "town:lodge", TownRoom = "Lodge", BuildingId = "lodge", Name = "Hunters' Lodge", ZhName = "獵人木屋", SceneStyle = "interior", Description = "Pine beams smell of resin and leather. Yew bows line the timber rack opposite cured pelts and trail maps.", ZhDescription = "松木樑柱散發著松脂與皮革的氣息，紫杉長弓排在木架上，對面掛著鞣製毛皮與山林地圖。", Rows = new List<string> { "######", "#....#", "#....#", "#....#", "######" }, ExitX = 2, ExitY = 1, ExitDir = "n", EnterFacing = "s", OutsideX = 17, OutsideY = 17, OutsideFacing = "n", Objects = new List<TownTileObject> { new TownTileObject { X = 1, Y = 3, TileType = "rack", PropType = "bowrack", Name = "Yew Bow Rack", ZhName = "長弓木架", Passable = true }, new TownTileObject { X = 4, Y = 3, TileType = "pelts", PropType = "pelts", Name = "Cured Pelts", ZhName = "鞣製毛皮", Passable = true } }, NpcHomes = new List<TownInteriorNpcHome> { new TownInteriorNpcHome { PlacementId = "trainer-ranger", X = 2, Y = 3 } } };
            data.Interiors["bakery"] = new TownInteriorDef { Id = "bakery", MapId = "town:bakery", TownRoom = "Square", BuildingId = "bakery", Name = "Golden Crust Bakery", ZhName = "金殼麵包坊", SceneStyle = "interior", Description = "The sweet scent of warm rye loaves, honey pastries, and pineapple tarts drifts from a brick hearth behind the flour-dusted counter.", ZhDescription = "剛出爐的黑麥麵包、蜂蜜糕點與鳳梨酥的甜香從磚窯飄出，沾著麵粉的木櫃檯上擺滿了點心。", Rows = new List<string> { "#####", "#...#", "#...#", "#...#", "#####" }, ExitX = 2, ExitY = 1, ExitDir = "n", EnterFacing = "s", OutsideX = 7, OutsideY = 13, OutsideFacing = "n", Objects = new List<TownTileObject> { new TownTileObject { X = 2, Y = 3, TileType = "counter", PropType = "counter", Name = "Bakery Counter", ZhName = "麵包櫃檯", Passable = true } }, NpcHomes = new List<TownInteriorNpcHome> {  } };
            data.Interiors["herbalist"] = new TownInteriorDef { Id = "herbalist", MapId = "town:herbalist", TownRoom = "Square", BuildingId = "herbalist", Name = "Moonleaf Herbalist", ZhName = "月葉藥草鋪", SceneStyle = "interior", Description = "Bundles of dried mint, chamomile, and silverleaf hang from the rafters above shelves of stoppered glass vials.", ZhDescription = "成束乾燥薄荷、洋甘菊與銀葉草垂掛在屋樑下，木架上擺滿了封口玻璃藥瓶。", Rows = new List<string> { "#####", "#...#", "#...#", "#...#", "#####" }, ExitX = 2, ExitY = 3, ExitDir = "s", EnterFacing = "n", OutsideX = 3, OutsideY = 5, OutsideFacing = "s", Objects = new List<TownTileObject> { new TownTileObject { X = 2, Y = 1, TileType = "bookshelf", PropType = "shelves", Name = "Herb Shelves", ZhName = "藥草木架", Passable = true } }, NpcHomes = new List<TownInteriorNpcHome> {  } };
            data.Interiors["cottage"] = new TownInteriorDef { Id = "cottage", MapId = "town:cottage", TownRoom = "Square", BuildingId = "cottage", Name = "Lanternmaker's Cottage", ZhName = "提燈匠小屋", SceneStyle = "interior", Description = "Rows of brass and colored-glass lanterns glow softly across the workbench beside a tidy stone hearth.", ZhDescription = "一排黃銅與彩繪玻璃提燈在工作台上柔和發光，一旁是整潔的小石爐。", Rows = new List<string> { "#####", "#...#", "#...#", "#...#", "#####" }, ExitX = 2, ExitY = 3, ExitDir = "s", EnterFacing = "n", OutsideX = 7, OutsideY = 5, OutsideFacing = "s", Objects = new List<TownTileObject> { new TownTileObject { X = 2, Y = 1, TileType = "table", PropType = "lanterns", Name = "Lantern Workbench", ZhName = "提燈工作台", Passable = true } }, NpcHomes = new List<TownInteriorNpcHome> {  } };
            return data;
        }
    }

    public static class TownGridValidator
    {
        public static List<string> Validate(TownGridData data, AreaMap town, IDictionary<string, AreaMap> interiors)
        {
            var errors = new List<string>();
            if (data == null || data.Rows == null || data.Rows.Count == 0)
            {
                errors.Add("Town grid has no rows.");
                return errors;
            }

            if (!town.InBounds(town.StartX, town.StartY) || !town.Walkable(town.StartX, town.StartY))
            {
                errors.Add($"Town start ({town.StartX},{town.StartY}) is not walkable.");
                return errors;
            }

            // BFS reachability on outdoor town map
            var reachable = FloodFill(town, town.StartX, town.StartY);
            for (var y = 0; y < town.Height; y++)
            {
                for (var x = 0; x < town.Width; x++)
                {
                    if (town.Walkable(x, y) && !reachable.Contains((x, y)))
                    {
                        errors.Add($"Isolated walkable town tile at ({x},{y}).");
                    }
                }
            }

            ValidateBuildingFootprints(data, town, interiors, errors);
            ValidateLandmarkDirections(data, errors);

            // Check every landmark is reachable
            foreach (var lm in data.Landmarks.Values)
            {
                if (string.Equals(lm.MapId, MapIds.Town, StringComparison.OrdinalIgnoreCase))
                {
                    if (!reachable.Contains((lm.X, lm.Y)))
                    {
                        errors.Add($"Outdoor landmark '{lm.Id}' at ({lm.X},{lm.Y}) is not reachable from square.");
                    }
                }
                else
                {
                    if (!interiors.TryGetValue(lm.MapId, out var interior))
                    {
                        errors.Add($"Landmark '{lm.Id}' references missing interior map '{lm.MapId}'.");
                        continue;
                    }
                    if (!interior.Walkable(lm.X, lm.Y))
                    {
                        errors.Add($"Interior landmark '{lm.Id}' at ({lm.X},{lm.Y}) in '{lm.MapId}' is not walkable.");
                    }
                    if (!lm.OutsideX.HasValue || !lm.OutsideY.HasValue || !reachable.Contains((lm.OutsideX.Value, lm.OutsideY.Value)))
                    {
                        errors.Add($"Building landmark '{lm.Id}' outside door is not reachable from square.");
                    }
                }
            }

            // Check every door leads inside a valid interior and back outside
            foreach (var kv in town.Portals)
            {
                var portal = kv.Value;
                if (!interiors.TryGetValue(portal.TargetMapId, out var interior))
                {
                    errors.Add($"Door at ({kv.Key.X},{kv.Key.Y},{kv.Key.Dir}) targets missing map '{portal.TargetMapId}'.");
                    continue;
                }
                if (!interior.Walkable(portal.TargetX, portal.TargetY))
                {
                    errors.Add($"Door at ({kv.Key.X},{kv.Key.Y},{kv.Key.Dir}) targets unwalkable tile ({portal.TargetX},{portal.TargetY}) in '{portal.TargetMapId}'.");
                }
            }

            // Check every interior has no isolated walkable tiles and has a valid exit door back to town
            foreach (var kv in interiors)
            {
                var map = kv.Value;
                var startX = map.StartX;
                var startY = map.StartY;
                if (!map.Walkable(startX, startY))
                {
                    errors.Add($"Interior '{kv.Key}' start ({startX},{startY}) is not walkable.");
                    continue;
                }
                var insideReach = FloodFill(map, startX, startY);
                for (var y = 0; y < map.Height; y++)
                {
                    for (var x = 0; x < map.Width; x++)
                    {
                        if (map.Walkable(x, y) && !insideReach.Contains((x, y)))
                        {
                            errors.Add($"Isolated walkable tile in interior '{kv.Key}' at ({x},{y}).");
                        }
                    }
                }
                var hasExit = false;
                foreach (var p in map.Portals.Values)
                {
                    if (p.IsExit && string.Equals(p.TargetMapId, MapIds.Town, StringComparison.OrdinalIgnoreCase) &&
                        town.Walkable(p.TargetX, p.TargetY))
                    {
                        hasExit = true;
                        break;
                    }
                }
                if (!hasExit)
                {
                    errors.Add($"Interior '{kv.Key}' has no valid exit portal back to town.");
                }
            }

            return errors;
        }

        private static void ValidateBuildingFootprints(TownGridData data, AreaMap town, IDictionary<string, AreaMap> interiors, List<string> errors)
        {
            foreach (var it in data.Interiors.Values)
            {
                var tiles = new List<(int X, int Y)>();
                for (var y = 0; y < town.Height; y++)
                for (var x = 0; x < town.Width; x++)
                {
                    if (string.Equals(town[x, y].BuildingId, it.BuildingId, StringComparison.OrdinalIgnoreCase))
                        tiles.Add((x, y));
                }
                if (tiles.Count == 0)
                {
                    errors.Add($"Building '{it.Id}' has no outdoor footprint.");
                    continue;
                }
                var minX = tiles.Min(t => t.X);
                var maxX = tiles.Max(t => t.X);
                var minY = tiles.Min(t => t.Y);
                var maxY = tiles.Max(t => t.Y);
                var footW = maxX - minX + 1;
                var footH = maxY - minY + 1;
                if (!interiors.TryGetValue(it.MapId, out var imap)) continue;
                var walkW = Math.Max(0, imap.Width - 2);
                var walkH = Math.Max(0, imap.Height - 2);
                if (walkW != footW || walkH != footH)
                {
                    errors.Add($"Interior '{it.Id}' walkable size {walkW}x{walkH} does not match outdoor footprint {footW}x{footH}.");
                }

                if (!town.InBounds(it.OutsideX, it.OutsideY) || !town.Walkable(it.OutsideX, it.OutsideY))
                {
                    errors.Add($"Building '{it.Id}' door tile ({it.OutsideX},{it.OutsideY}) is not a walkable street.");
                    continue;
                }
                var doorDir = Directions.Opposite(TownGridData.ParseDirection(it.OutsideFacing, Direction.South));
                if (data.Landmarks.TryGetValue(it.Id, out var lm) && !string.IsNullOrWhiteSpace(lm.DoorDir))
                    doorDir = TownGridData.ParseDirection(lm.DoorDir, doorDir);
                Directions.Offset(doorDir, out var dx, out var dy);
                var bx = it.OutsideX + dx;
                var by = it.OutsideY + dy;
                if (!town.InBounds(bx, by) || !string.Equals(town[bx, by].BuildingId, it.BuildingId, StringComparison.OrdinalIgnoreCase))
                {
                    errors.Add($"Building '{it.Id}' door at ({it.OutsideX},{it.OutsideY}) does not face its footprint.");
                }
            }
        }

        private static void ValidateLandmarkDirections(TownGridData data, List<string> errors)
        {
            if (!data.Landmarks.TryGetValue("square", out var square)) return;
            void Expect(string id, string dir)
            {
                if (!data.Landmarks.TryGetValue(id, out var lm)) return;
                int x, y;
                if (string.Equals(lm.MapId, MapIds.Town, StringComparison.OrdinalIgnoreCase))
                {
                    x = lm.X; y = lm.Y;
                }
                else if (lm.OutsideX.HasValue && lm.OutsideY.HasValue)
                {
                    x = lm.OutsideX.Value; y = lm.OutsideY.Value;
                }
                else return;
                var dx = x - square.X;
                var dy = y - square.Y;
                var ok = dir switch
                {
                    "n" => dy < 0 && Math.Abs(dy) >= Math.Abs(dx),
                    "s" => dy > 0 && Math.Abs(dy) >= Math.Abs(dx),
                    "e" => dx > 0 && Math.Abs(dx) >= Math.Abs(dy),
                    "w" => dx < 0 && Math.Abs(dx) >= Math.Abs(dy),
                    _ => false
                };
                if (!ok) errors.Add($"Landmark '{id}' is not {dir} of the town square.");
            }
            Expect("tavern", "n");
            Expect("gate", "e");
            Expect("arena", "s");
            Expect("hall", "w");
        }

        private static HashSet<(int X, int Y)> FloodFill(AreaMap map, int sx, int sy)
        {
            var seen = new HashSet<(int X, int Y)>();
            var q = new Queue<(int X, int Y)>();
            seen.Add((sx, sy));
            q.Enqueue((sx, sy));
            while (q.Count > 0)
            {
                var (x, y) = q.Dequeue();
                for (var i = 0; i < 4; i++)
                {
                    var dir = (Direction)i;
                    var edge = map.GetEdge(x, y, dir);
                    if (edge.Kind == EdgeKind.Wall) continue;
                    Directions.Offset(dir, out var dx, out var dy);
                    var nx = x + dx;
                    var ny = y + dy;
                    if (map.Walkable(nx, ny) && seen.Add((nx, ny)))
                    {
                        q.Enqueue((nx, ny));
                    }
                }
            }
            return seen;
        }
    }
}
