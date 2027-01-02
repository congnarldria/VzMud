using System;
using System.Collections.Generic;

namespace Game.Core
{
    public sealed class NpcTemplate
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Kind { get; set; } = "monster";
        /// <summary>Fixed creature level. Zero uses the dungeon depth.</summary>
        public int Level { get; set; }
        /// <summary>Power on the same scale as levels. Zero uses the creature's level.</summary>
        public int Power { get; set; }
        public int Hp { get; set; } = 12;
        public int HpPerDepth { get; set; }
        public int Atk { get; set; } = 5;
        public int AtkPerDepth { get; set; }
        public int Def { get; set; } = 1;
        public int Spd { get; set; } = 5;
        public int MoveRange { get; set; } = 2;
        public int AttackRange { get; set; } = 1;
        public bool Aggressive { get; set; } = true;
        public int RespawnSeconds { get; set; }
        public int GoldMin { get; set; }
        public int GoldMax { get; set; }
        public double GoldChance { get; set; }
        public List<string> Aliases { get; set; } = new List<string>();
        public List<DropEntry> Drops { get; set; } = new List<DropEntry>();
        public string Zh { get; set; } = "";
        public string ClassId { get; set; } = "";
        public string Description { get; set; } = "";
        public string ZhDescription { get; set; } = "";
        public List<BilingualText> Talk { get; set; } = new List<BilingualText>();
        /// <summary>Peaceful NPC that fights back only when a player explicitly attacks it.</summary>
        public bool Provokable { get; set; }
        /// <summary>Elite monsters may occasionally spawn with contextual innate statuses.</summary>
        public bool Elite { get; set; }

        public bool IsMonster
        {
            get { return !string.Equals(Kind, "npc", StringComparison.OrdinalIgnoreCase); }
        }
    }

    public sealed class DropEntry
    {
        public string ItemId { get; set; } = "";
        public double Chance { get; set; }
        public int MinCount { get; set; } = 1;
        public int MaxCount { get; set; } = 1;
    }

    public sealed class BilingualText
    {
        public string En { get; set; } = "";
        public string Zh { get; set; } = "";
    }

    public sealed class SecretPassageDef
    {
        public string Id { get; set; } = "";
        public string MapId { get; set; } = "dungeon:1";
        public int X { get; set; }
        public int Y { get; set; }
        public string Side { get; set; } = "n";
        public string Kind { get; set; } = "hidden-door"; // hidden-door, pivoting-slab, crawlspace, illusion-wall
        public int DestX { get; set; }
        public int DestY { get; set; }
        public bool OneWay { get; set; }
        public string KeyItemId { get; set; } = "";
        public List<string> Classes { get; set; } = new List<string>();
        public string TriggerAction { get; set; } = "search"; // search, push, pull, touch
        public string En { get; set; } = "Hidden Door";
        public string Zh { get; set; } = "暗門";
        /// <summary>Reserved for future destructible walls. Destruction is currently disabled.</summary>
        public bool Breakable { get; set; }
        /// <summary>Reserved wall HP field. Not active yet.</summary>
        public int Hp { get; set; }
    }

    public sealed class WallFeatureDef
    {
        public string Id { get; set; } = "";
        public string En { get; set; } = "";
        public string Zh { get; set; } = "";
        public bool Interactable { get; set; }
        public string ActionHint { get; set; } = "";
    }

    public sealed class WorldSettings
    {
        public int CorpseDecaySeconds { get; set; } = 180;
        public int DefaultRespawnSeconds { get; set; } = 60;
        public int ChestRespawnSeconds { get; set; } = 600;
        public double AmbientChance { get; set; } = 0.12;
        public int AmbientIntervalMs { get; set; } = 30000;
        public Dictionary<string, List<BilingualText>> Ambient { get; set; } = new Dictionary<string, List<BilingualText>>(StringComparer.OrdinalIgnoreCase);
        public List<BilingualText> WallDescriptions { get; set; } = new List<BilingualText>();
        public List<SecretPassageDef> SecretPassages { get; set; } = new List<SecretPassageDef>();
        public List<TileStateDef> TileStates { get; set; } = new List<TileStateDef>();
        public HazardDensityConfig HazardDensity { get; set; } = new HazardDensityConfig();
        public List<DungeonLevelDef> Dungeons { get; set; } = new List<DungeonLevelDef>();
        public int LinkDeadSeconds { get; set; } = 120;
        public int AfkIdleMinutes { get; set; } = 5;
        public int PassingThroughSeconds { get; set; } = 10;
        public int TownReturnCastMs { get; set; } = 3000;
        public List<string> UnlimitedOccupancyTiles { get; set; } = new List<string> { "town|1,3", "town|1,2", "town|2,2", "town|2,3", "town|2,4" };
        public List<AffiliationDef> Factions { get; set; } = new List<AffiliationDef>();
        public List<AffiliationDef> Nations { get; set; } = new List<AffiliationDef>();
        public int TraceDecaySeconds { get; set; } = 600;
        public List<SensingSkillDef> SensingSkills { get; set; } = new List<SensingSkillDef>();
        public List<string> MapRevealMaps { get; set; } = new List<string> { "town", "arena" };
        public List<NpcRankDef> NpcRanks { get; set; } = new List<NpcRankDef>();
        public int MaxPlayersPerTile { get; set; } = 10;
        public CrowdingConfig Crowding { get; set; } = new CrowdingConfig();
        public AntiCrowdConfig AntiCrowd { get; set; } = new AntiCrowdConfig();
        public SpatialRiftConfig SpatialRift { get; set; } = new SpatialRiftConfig();
        public OutmatchedConfig Outmatched { get; set; } = new OutmatchedConfig();
        public CastOutcomeConfig CastOutcome { get; set; } = new CastOutcomeConfig();
        public List<WallFeatureDef> WallFeatures { get; set; } = new List<WallFeatureDef>();
        public Dictionary<string, List<BilingualText>> DungeonTileDescriptions { get; set; } = new Dictionary<string, List<BilingualText>>(StringComparer.OrdinalIgnoreCase);
        public int ChestGoldMin { get; set; } = 6;
        public int ChestGoldMax { get; set; } = 20;
        public double ChestGoldChance { get; set; } = 0.9;
        public List<DropEntry> ChestDrops { get; set; } = new List<DropEntry>();
    }

    public sealed class NpcPlacement
    {
        public string Id { get; set; } = "";
        public string TemplateId { get; set; } = "";
        public string Name { get; set; } = "";
        public string MapId { get; set; } = "";
        public int X { get; set; }
        public int Y { get; set; }
    }

    public sealed class ItemTemplate
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Zh { get; set; } = "";
        public string Kind { get; set; } = "potion";
        public int AtkBonus { get; set; }
        public int DefBonus { get; set; }
        public int HealAmount { get; set; }
        public string ScrollKind { get; set; } = "";
        public string ScrollEnchantId { get; set; } = "";
        public string ScrollGear { get; set; } = "";
        public string GearType { get; set; } = "";
        public List<string> Classes { get; set; } = new List<string>();
    }

    public sealed class RoomOverride
    {
        public string MapId { get; set; } = "";
        public string? Room { get; set; }
        public int? X { get; set; }
        public int? Y { get; set; }
        public string? Name { get; set; }
        public string? Description { get; set; }
        public string? Exits { get; set; }
        public string? ZhName { get; set; }
        public string? ZhDescription { get; set; }
        public string? ZhExits { get; set; }
        public bool Custom { get; set; }
        /// <summary>Building id. Rooms sharing an id form one building; empty means outdoors. Null uses the default.</summary>
        public string? Building { get; set; }
        /// <summary>First-person scenery style: city, interior, arena or dungeon. Empty picks a default from the room.</summary>
        public string? SceneStyle { get; set; }
        /// <summary>Scenery props drawn in the first-person view, taken from the room description.</summary>
        public List<SceneProp>? Scene { get; set; }
    }

    /// <summary>One scenery prop in the first-person view.</summary>
    public sealed class SceneProp
    {
        /// <summary>Prop kind, for example fountain, stall, hearth or bookshelves. Unknown kinds are ignored.</summary>
        public string Type { get; set; } = "";
        /// <summary>Placement: ahead, center, left, right, far, near, far-left, far-right, near-left or near-right.</summary>
        public string Pos { get; set; } = "ahead";
        public string? Color { get; set; }
        public string? Color2 { get; set; }
        /// <summary>Optional entity id that is drawn next to this prop, for example merchant.</summary>
        public string? Near { get; set; }
    }

    public sealed class ShopEntry
    {
        public string ItemId { get; set; } = "";
        public int Price { get; set; }
        public string QualityId { get; set; } = "";
    }

    public sealed class ContentPack
    {
        public List<NpcTemplate> Templates { get; set; } = new List<NpcTemplate>();
        public List<NpcPlacement> Placements { get; set; } = new List<NpcPlacement>();
        public List<ItemTemplate> Items { get; set; } = new List<ItemTemplate>();
        public List<RoomOverride> Rooms { get; set; } = new List<RoomOverride>();
        public List<ShopEntry> Shop { get; set; } = new List<ShopEntry>();
        public Dictionary<string, Dictionary<string, string>> Help { get; set; } =
            new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        public ColorScheme Colors { get; set; } = ColorScheme.CreateDefault();
        public WorldSettings World { get; set; } = new WorldSettings();
        public TownGridData TownGrid { get; set; } = TownGridData.CreateDefault();
        public ModifierCatalog Modifiers { get; set; } = ModifierCatalog.CreateDefault();
        public EnchantmentCatalog Enchantments { get; set; } = EnchantmentCatalog.CreateDefault();
        public GemCatalog Gems { get; set; } = GemCatalog.CreateDefault();
        public QualityCatalog Quality { get; set; } = QualityCatalog.CreateDefault();
        public UpgradeCatalog Upgrades { get; set; } = UpgradeCatalog.CreateDefault();
        public SkillCatalog Skills { get; set; } = SkillCatalog.CreateDefault();
        public ClassCatalog Classes { get; set; } = ClassCatalog.CreateDefault();
        public AffinityCatalog Affinities { get; set; } = AffinityCatalog.CreateDefault();
        public FoodCatalog Foods { get; set; } = FoodCatalog.CreateDefault();
        public SpatialSkillCatalog SpatialSkills { get; set; } = SpatialSkillCatalog.CreateDefault();
        public ClassSkillCatalog ClassSkills { get; set; } = ClassSkillCatalog.CreateDefault();
        public QuirkyStatusCatalog QuirkyStatuses { get; set; } = QuirkyStatusCatalog.CreateDefault();

        public NpcTemplate? FindTemplate(string id)
        {
            for (var i = 0; i < Templates.Count; i++)
            {
                if (string.Equals(Templates[i].Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    return Templates[i];
                }
            }

            return null;
        }

        public ItemTemplate? FindItem(string id)
        {
            for (var i = 0; i < Items.Count; i++)
            {
                if (string.Equals(Items[i].Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    return Items[i];
                }
            }

            return null;
        }

        public static ContentPack CreateBuiltIn()
        {
            var pack = new ContentPack();
            pack.Templates.Add(new NpcTemplate
            {
                Id = "goblin", Name = "Goblin", Zh = "哥布林", Kind = "monster",
                Hp = 12, HpPerDepth = 1, Atk = 5, AtkPerDepth = 1, Def = 1, Spd = 5, Aggressive = true,
                RespawnSeconds = 60, GoldMin = 3, GoldMax = 8, GoldChance = 0.85,
                Aliases = new List<string> { "goblin" },
                Drops = new List<DropEntry>
                {
                    new DropEntry { ItemId = "rag", Chance = 0.55, MinCount = 1, MaxCount = 2 },
                    new DropEntry { ItemId = "potion", Chance = 0.25, MinCount = 1, MaxCount = 1 },
                    new DropEntry { ItemId = "goblin-ear", Chance = 0.18, MinCount = 1, MaxCount = 1 },
                    new DropEntry { ItemId = "rusty-dagger", Chance = 0.12, MinCount = 1, MaxCount = 1 },
                    new DropEntry { ItemId = "silver-ring", Chance = 0.03, MinCount = 1, MaxCount = 1 },
                    new DropEntry { ItemId = "scroll-flame", Chance = 0.02, MinCount = 1, MaxCount = 1 },
                    new DropEntry { ItemId = "ruby", Chance = 0.02, MinCount = 1, MaxCount = 1 }
                }
            });
            pack.Templates.Add(new NpcTemplate
            {
                Id = "slime", Name = "Slime", Zh = "史萊姆", Kind = "monster",
                Hp = 10, HpPerDepth = 1, Atk = 4, Def = 2, Spd = 3, Aggressive = true,
                RespawnSeconds = 60, GoldMin = 2, GoldMax = 6, GoldChance = 0.7,
                Aliases = new List<string> { "slime" },
                Drops = new List<DropEntry>
                {
                    new DropEntry { ItemId = "slime-gel", Chance = 0.7, MinCount = 1, MaxCount = 2 },
                    new DropEntry { ItemId = "potion", Chance = 0.2, MinCount = 1, MaxCount = 1 },
                    new DropEntry { ItemId = "mana-draught", Chance = 0.08, MinCount = 1, MaxCount = 1 },
                    new DropEntry { ItemId = "cloudy-emerald", Chance = 0.02, MinCount = 1, MaxCount = 1 }
                }
            });
            pack.Templates.Add(new NpcTemplate
            {
                Id = "skeleton", Name = "Skeleton", Zh = "骷髏", Kind = "monster",
                Hp = 16, HpPerDepth = 2, Atk = 7, AtkPerDepth = 1, Def = 3, Spd = 4, Aggressive = true,
                RespawnSeconds = 240, GoldMin = 6, GoldMax = 14, GoldChance = 0.9,
                Aliases = new List<string> { "skeleton" },
                Drops = new List<DropEntry>
                {
                    new DropEntry { ItemId = "bone", Chance = 0.65, MinCount = 1, MaxCount = 3 },
                    new DropEntry { ItemId = "potion", Chance = 0.3, MinCount = 1, MaxCount = 1 },
                    new DropEntry { ItemId = "leather-cap", Chance = 0.15, MinCount = 1, MaxCount = 1 },
                    new DropEntry { ItemId = "sword", Chance = 0.08, MinCount = 1, MaxCount = 1 },
                    new DropEntry { ItemId = "bone-charm", Chance = 0.06, MinCount = 1, MaxCount = 1 },
                    new DropEntry { ItemId = "scroll-upgrade-weapon", Chance = 0.02, MinCount = 1, MaxCount = 1 },
                    new DropEntry { ItemId = "iron-key", Chance = 0.04, MinCount = 1, MaxCount = 1 }
                }
            });
            pack.Templates.Add(new NpcTemplate
            {
                Id = "person", Name = "Townsperson", Zh = "鎮民", Kind = "npc",
                Hp = 20, Atk = 1, Def = 0, Spd = 3, Aggressive = false,
                RespawnSeconds = 60,
                Aliases = new List<string> { "person", "npc", "townsperson" }
            });
            pack.Placements.Add(new NpcPlacement { Id = "goblin-1", TemplateId = "goblin", MapId = "dungeon:1", X = 3, Y = 1 });
            pack.Placements.Add(new NpcPlacement { Id = "slime-1", TemplateId = "slime", MapId = "dungeon:1", X = 1, Y = 5 });
            pack.Placements.Add(new NpcPlacement { Id = "skeleton-1", TemplateId = "skeleton", MapId = "dungeon:1", X = 9, Y = 11 });
            pack.Items.Add(new ItemTemplate { Id = "potion", Name = "Potion", Zh = "藥水", Kind = "potion", HealAmount = 12 });
            pack.Items.Add(new ItemTemplate { Id = "sword", Name = "Shortsword", Zh = "短劍", Kind = "weapon", AtkBonus = 2 });
            pack.Items.Add(new ItemTemplate { Id = "rag", Name = "Torn Rag", Zh = "破布", Kind = "misc" });
            pack.Items.Add(new ItemTemplate { Id = "slime-gel", Name = "Slime Gel", Zh = "史萊姆膠", Kind = "misc" });
            pack.Items.Add(new ItemTemplate { Id = "bone", Name = "Bone Shard", Zh = "骨片", Kind = "misc" });
            pack.Items.Add(new ItemTemplate { Id = "goblin-ear", Name = "Goblin Ear", Zh = "哥布林耳朵", Kind = "misc" });
            pack.Items.Add(new ItemTemplate { Id = "rusty-dagger", Name = "Rusty Dagger", Zh = "生鏽匕首", Kind = "weapon", AtkBonus = 1 });
            pack.Items.Add(new ItemTemplate { Id = "leather-cap", Name = "Leather Cap", Zh = "皮帽", Kind = "armor", DefBonus = 1 });
            pack.Items.Add(new ItemTemplate { Id = "mana-draught", Name = "Mana Draught", Zh = "魔力藥劑", Kind = "potion", HealAmount = 18 });
            pack.Items.Add(new ItemTemplate { Id = "silver-ring", Name = "Silver Ring", Zh = "銀戒指", Kind = "misc" });
            pack.Items.Add(new ItemTemplate { Id = "bone-charm", Name = "Bone Charm", Zh = "骨符", Kind = "armor", DefBonus = 2 });
            pack.Items.Add(new ItemTemplate { Id = "cloudy-emerald", Name = "Cloudy Emerald", Zh = "混濁綠寶石", Kind = "misc" });
            pack.Items.Add(new ItemTemplate { Id = "iron-key", Name = "Iron Key", Zh = "鐵鑰匙", Kind = "misc" });
            AddScrollAndGemTemplates(pack);
            pack.Shop.Add(new ShopEntry { ItemId = "potion", Price = 10 });
            pack.Shop.Add(new ShopEntry { ItemId = "scroll-flame", Price = 40, QualityId = "fine" });
            pack.Shop.Add(new ShopEntry { ItemId = "scroll-frost", Price = 40, QualityId = "fine" });
            pack.Shop.Add(new ShopEntry { ItemId = "scroll-holy", Price = 55, QualityId = "superior" });
            pack.Shop.Add(new ShopEntry { ItemId = "scroll-protection", Price = 40, QualityId = "fine" });
            pack.Shop.Add(new ShopEntry { ItemId = "scroll-upgrade-weapon", Price = 50, QualityId = "fine" });
            pack.Shop.Add(new ShopEntry { ItemId = "scroll-upgrade-armor", Price = 50, QualityId = "superior" });
            pack.Colors = ColorScheme.CreateDefault();
            pack.World = CreateDefaultWorld();
            pack.Modifiers = ModifierCatalog.CreateDefault();
            pack.Enchantments = EnchantmentCatalog.CreateDefault();
            pack.Gems = GemCatalog.CreateDefault();
            pack.Quality = QualityCatalog.CreateDefault();
            pack.Upgrades = UpgradeCatalog.CreateDefault();
            pack.Skills = SkillCatalog.CreateDefault();
            pack.Classes = ClassCatalog.CreateDefault();
            pack.Affinities = AffinityCatalog.CreateDefault();
            AddTrainers(pack);
            BuiltInTownNpcs.Add(pack);
            pack.Rooms.Add(new RoomOverride
            {
                MapId = "town", Room = "square", Name = "Town Square",
                Description = "A square busy with adventurers. North is the tavern, east is the dungeon gate, south is the arena, west is the Warriors' Hall.",
                Exits = "north (tavern), east (dungeon gate), south (arena), west (Warriors' Hall)"
            });
            pack.Rooms.Add(new RoomOverride
            {
                MapId = "town", Room = "tavern", Name = "Tavern",
                Description = "The hearth is warm. The keeper polishes a mug. Type rest, or buy potion. East is the temple.",
                Exits = "south (square), east (temple)"
            });
            pack.Rooms.Add(new RoomOverride
            {
                MapId = "town", Room = "gate", Name = "Dungeon Gate",
                Description = "A huge stone door leads underground. Type enter to start exploring. South is the Mage Tower.",
                Exits = "west (square), south (Mage Tower)"
            });
            pack.Rooms.Add(new RoomOverride
            {
                MapId = "town", Room = "arena", Name = "Arena",
                Description = "Old sword marks scar the sand. Type challenge <name> to fight in real time. West is a back alley, east is the Ranger Lodge.",
                Exits = "north (square), west (back alley), east (Ranger Lodge)"
            });
            pack.Rooms.Add(new RoomOverride
            {
                MapId = "arena", X = 2, Y = 2, Name = "Arena",
                Description = "Old sword marks scar the sand. Type challenge <name> to fight in real time."
            });
            pack.Rooms.Add(Room("hall", "Warriors' Hall", "Weapon racks line the walls. The guildmaster trains new warriors.", "east (square)"));
            pack.Rooms.Add(Room("tower", "Mage Tower", "Star charts cover the tables. The archmage watches the stair.", "north (dungeon gate)"));
            pack.Rooms.Add(Room("alley", "Back Alley", "A narrow alley behind the arena. The rogue master waits in the shade.", "east (arena)"));
            pack.Rooms.Add(Room("temple", "Temple", "Quiet lamps burn beside the altar. The high priest keeps the rites.", "west (tavern), east (bard stage)"));
            pack.Rooms.Add(Room("lodge", "Ranger Lodge", "Bows and trail maps hang by the door. The ranger master studies the road.", "west (arena)"));
            pack.Rooms.Add(Room("stage", "Bard Stage", "A small stage faces empty benches. The bard master tunes a lute.", "west (temple)"));
            return pack;
        }

        private static RoomOverride Room(string key, string name, string description, string exits)
        {
            return new RoomOverride { MapId = "town", Room = key, Name = name, Description = description, Exits = exits };
        }

        private static void AddTrainers(ContentPack pack)
        {
            pack.Templates.Add(Trainer("guildmaster", "Guildmaster", "戰士長", "warrior", "guildmaster", "warrior"));
            pack.Templates.Add(Trainer("archmage", "Archmage", "大法師", "mage", "archmage", "mage"));
            pack.Templates.Add(Trainer("roguemaster", "Rogue Master", "盜賊大師", "rogue", "roguemaster", "rogue"));
            pack.Templates.Add(Trainer("highpriest", "High Priest", "大祭司", "priest", "highpriest", "cleric"));
            pack.Templates.Add(Trainer("rangermaster", "Ranger Master", "遊俠大師", "ranger", "rangermaster", "ranger"));
            pack.Templates.Add(Trainer("bardmaster", "Bard Master", "吟遊詩人導師", "bard", "bardmaster", "bard"));
            pack.Placements.Add(new NpcPlacement { Id = "trainer-warrior", TemplateId = "guildmaster", MapId = "town:hall", X = 2, Y = 2 });
            pack.Placements.Add(new NpcPlacement { Id = "trainer-mage", TemplateId = "archmage", MapId = "town:tower", X = 2, Y = 2 });
            pack.Placements.Add(new NpcPlacement { Id = "trainer-rogue", TemplateId = "roguemaster", MapId = MapIds.Town, X = 3, Y = 19 });
            pack.Placements.Add(new NpcPlacement { Id = "trainer-cleric", TemplateId = "highpriest", MapId = "town:temple", X = 2, Y = 1 });
            pack.Placements.Add(new NpcPlacement { Id = "trainer-ranger", TemplateId = "rangermaster", MapId = "town:lodge", X = 2, Y = 2 });
            pack.Placements.Add(new NpcPlacement { Id = "trainer-bard", TemplateId = "bardmaster", MapId = "town:stage", X = 2, Y = 1 });
        }

        private static NpcTemplate Trainer(string id, string name, string zh, string aliasA, string aliasB, string classId)
        {
            return new NpcTemplate
            {
                Id = id,
                Name = name,
                Zh = zh,
                Kind = "npc",
                Hp = 40,
                Atk = 1,
                Def = 0,
                Spd = 3,
                Aggressive = false,
                RespawnSeconds = 60,
                ClassId = classId,
                Aliases = new List<string> { id, aliasA, aliasB, "trainer" }
            };
        }

        private static NpcPlacement Place(string id, string templateId, int x, int y)
        {
            return new NpcPlacement { Id = id, TemplateId = templateId, MapId = "town", X = x, Y = y };
        }

        public string? Validate()
        {
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < Templates.Count; i++)
            {
                var t = Templates[i];
                if (string.IsNullOrWhiteSpace(t.Id) || string.IsNullOrWhiteSpace(t.Name) || string.IsNullOrWhiteSpace(t.Zh))
                {
                    return "Each NPC template needs an id, an English name, and a zh-TW name.";
                }

                if (!ids.Add(t.Id))
                {
                    return "Duplicate NPC template id: " + t.Id;
                }
            }

            var placementIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < Placements.Count; i++)
            {
                var p = Placements[i];
                if (string.IsNullOrWhiteSpace(p.Id) || string.IsNullOrWhiteSpace(p.TemplateId) || string.IsNullOrWhiteSpace(p.MapId))
                {
                    return "Each placement needs id, templateId, and mapId.";
                }

                if (!placementIds.Add(p.Id))
                {
                    return "Duplicate placement id: " + p.Id;
                }

                if (FindTemplate(p.TemplateId) == null)
                {
                    return "Placement " + p.Id + " uses unknown template " + p.TemplateId + ".";
                }
            }

            var itemIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < Items.Count; i++)
            {
                if (string.IsNullOrWhiteSpace(Items[i].Id) || string.IsNullOrWhiteSpace(Items[i].Name) || string.IsNullOrWhiteSpace(Items[i].Zh))
                {
                    return "Each item needs an id, an English name, and a zh-TW name.";
                }

                if (!itemIds.Add(Items[i].Id))
                {
                    return "Duplicate item id: " + Items[i].Id;
                }
            }

            for (var i = 0; i < Shop.Count; i++)
            {
                if (FindItem(Shop[i].ItemId) == null)
                {
                    return "Shop lists unknown item " + Shop[i].ItemId + ".";
                }

                if (Shop[i].Price < 0)
                {
                    return "Shop price cannot be negative.";
                }
            }

            if (World == null)
            {
                World = new WorldSettings();
            }

            if (Modifiers == null)
            {
                Modifiers = ModifierCatalog.CreateDefault();
            }

            var modifierError = Modifiers.Validate();
            if (modifierError != null)
            {
                return modifierError;
            }

            if (Enchantments == null)
            {
                Enchantments = EnchantmentCatalog.CreateDefault();
            }

            var enchantError = Enchantments.Validate();
            if (enchantError != null)
            {
                return enchantError;
            }

            if (Gems == null)
            {
                Gems = GemCatalog.CreateDefault();
            }

            var gemError = Gems.Validate();
            if (gemError != null)
            {
                return gemError;
            }

            if (Quality == null)
            {
                Quality = QualityCatalog.CreateDefault();
            }

            var qualityError = Quality.Validate();
            if (qualityError != null)
            {
                return qualityError;
            }

            if (Upgrades == null)
            {
                Upgrades = UpgradeCatalog.CreateDefault();
            }

            var upgradeError = Upgrades.Validate();
            if (upgradeError != null)
            {
                return upgradeError;
            }

            if (Skills == null)
            {
                Skills = SkillCatalog.CreateDefault();
            }

            var skillError = Skills.Validate();
            if (skillError != null)
            {
                return skillError;
            }

            if (Classes == null)
            {
                Classes = ClassCatalog.CreateDefault();
            }

            var classError = Classes.Validate();
            if (classError != null)
            {
                return classError;
            }

            if (Foods == null) Foods = FoodCatalog.CreateDefault();
            var foodErr = Foods.Validate();
            if (foodErr != null) return foodErr;
            if (SpatialSkills == null) SpatialSkills = SpatialSkillCatalog.CreateDefault();
            var spErr = SpatialSkills.Validate();
            if (spErr != null) return spErr;

            if (Affinities == null)
            {
                Affinities = AffinityCatalog.CreateDefault();
            }

            var affinityError = Affinities.Validate();
            if (affinityError != null)
            {
                return affinityError;
            }

            if (World.CorpseDecaySeconds < 1)
            {
                return "corpseDecaySeconds must be at least 1.";
            }

            if (World.DefaultRespawnSeconds < 1)
            {
                return "defaultRespawnSeconds must be at least 1.";
            }

            if (World.ChestRespawnSeconds < 1)
            {
                return "chestRespawnSeconds must be at least 1.";
            }

            if (World.ChestGoldMin < 0 || World.ChestGoldMax < World.ChestGoldMin)
            {
                return "Chest gold range is invalid.";
            }

            if (World.ChestGoldChance < 0 || World.ChestGoldChance > 1)
            {
                return "chestGoldChance must be between 0 and 1.";
            }

            if (World.ChestDrops == null)
            {
                World.ChestDrops = new List<DropEntry>();
            }

            for (var d = 0; d < World.ChestDrops.Count; d++)
            {
                var drop = World.ChestDrops[d];
                if (string.IsNullOrWhiteSpace(drop.ItemId) || FindItem(drop.ItemId) == null)
                {
                    return "Chest table drops unknown item " + drop.ItemId + ".";
                }

                if (drop.Chance < 0 || drop.Chance > 1)
                {
                    return "Chest drop chance must be between 0 and 1.";
                }

                if (drop.MinCount < 1 || drop.MaxCount < drop.MinCount)
                {
                    return "Chest drop count range is invalid.";
                }
            }

            for (var i = 0; i < Templates.Count; i++)
            {
                var t = Templates[i];
                if (t.RespawnSeconds < 0)
                {
                    return "Template " + t.Id + " respawnSeconds cannot be negative.";
                }

                if (t.GoldMin < 0 || t.GoldMax < t.GoldMin)
                {
                    return "Template " + t.Id + " has an invalid gold range.";
                }

                if (t.GoldChance < 0 || t.GoldChance > 1)
                {
                    return "Template " + t.Id + " goldChance must be between 0 and 1.";
                }

                if (t.Drops == null)
                {
                    t.Drops = new List<DropEntry>();
                }

                for (var d = 0; d < t.Drops.Count; d++)
                {
                    var drop = t.Drops[d];
                    if (string.IsNullOrWhiteSpace(drop.ItemId) || FindItem(drop.ItemId) == null)
                    {
                        return "Template " + t.Id + " drops unknown item " + drop.ItemId + ".";
                    }

                    if (drop.Chance < 0 || drop.Chance > 1)
                    {
                        return "Template " + t.Id + " drop chance must be between 0 and 1.";
                    }

                    if (drop.MinCount < 1 || drop.MaxCount < drop.MinCount)
                    {
                        return "Template " + t.Id + " drop count range is invalid.";
                    }
                }
            }

            return null;
        }

        public int RespawnSecondsFor(NpcTemplate? template)
        {
            var fallback = World != null && World.DefaultRespawnSeconds > 0 ? World.DefaultRespawnSeconds : 60;
            if (template == null || template.RespawnSeconds <= 0)
            {
                return fallback;
            }

            return template.RespawnSeconds;
        }

        public int CorpseDecaySeconds
        {
            get
            {
                if (World == null || World.CorpseDecaySeconds < 1)
                {
                    return 180;
                }

                return World.CorpseDecaySeconds;
            }
        }

        public int ChestRespawnSeconds
        {
            get
            {
                if (World == null || World.ChestRespawnSeconds < 1)
                {
                    return 600;
                }

                return World.ChestRespawnSeconds;
            }
        }

        public static WorldSettings CreateDefaultWorld()
        {
            return new WorldSettings
            {
                CorpseDecaySeconds = 180,
                DefaultRespawnSeconds = 60,
                ChestRespawnSeconds = 600,
                ChestGoldMin = 6,
                ChestGoldMax = 20,
                ChestGoldChance = 0.9,
                ChestDrops = new List<DropEntry>
                {
                    new DropEntry { ItemId = "rag", Chance = 0.45, MinCount = 1, MaxCount = 2 },
                    new DropEntry { ItemId = "potion", Chance = 0.4, MinCount = 1, MaxCount = 1 },
                    new DropEntry { ItemId = "rusty-dagger", Chance = 0.18, MinCount = 1, MaxCount = 1 },
                    new DropEntry { ItemId = "leather-cap", Chance = 0.16, MinCount = 1, MaxCount = 1 },
                    new DropEntry { ItemId = "mana-draught", Chance = 0.1, MinCount = 1, MaxCount = 1 },
                    new DropEntry { ItemId = "silver-ring", Chance = 0.06, MinCount = 1, MaxCount = 1 },
                    new DropEntry { ItemId = "cloudy-emerald", Chance = 0.03, MinCount = 1, MaxCount = 1 },
                    new DropEntry { ItemId = "scroll-protection", Chance = 0.02, MinCount = 1, MaxCount = 1 },
                    new DropEntry { ItemId = "scroll-upgrade-armor", Chance = 0.02, MinCount = 1, MaxCount = 1 },
                    new DropEntry { ItemId = "sapphire", Chance = 0.02, MinCount = 1, MaxCount = 1 },
                    new DropEntry { ItemId = "iron-key", Chance = 0.03, MinCount = 1, MaxCount = 1 }
                }
            };
        }

        private static void AddScrollAndGemTemplates(ContentPack pack)
        {
            pack.Items.Add(Scroll("scroll-flame", "Scroll of Flame", "火焰卷軸", "enchant", "flaming", "weapon"));
            pack.Items.Add(Scroll("scroll-frost", "Scroll of Frost", "冰霜卷軸", "enchant", "frost", "weapon"));
            pack.Items.Add(Scroll("scroll-holy", "Scroll of Holy", "神聖卷軸", "enchant", "holy", "weapon"));
            pack.Items.Add(Scroll("scroll-protection", "Scroll of Protection", "防護卷軸", "enchant", "protection", "armor"));
            pack.Items.Add(Scroll("scroll-upgrade-weapon", "Weapon Upgrade Scroll", "武器強化卷軸", "upgrade", "", "weapon"));
            pack.Items.Add(Scroll("scroll-upgrade-armor", "Armor Upgrade Scroll", "防具強化卷軸", "upgrade", "", "armor"));
            pack.Items.Add(new ItemTemplate { Id = "ruby", Name = "Ruby", Zh = "紅寶石", Kind = "misc" });
            pack.Items.Add(new ItemTemplate { Id = "sapphire", Name = "Sapphire", Zh = "藍寶石", Kind = "misc" });
            pack.Items.Add(new ItemTemplate { Id = "emerald", Name = "Emerald", Zh = "綠寶石", Kind = "misc" });
            pack.Items.Add(new ItemTemplate { Id = "topaz", Name = "Topaz", Zh = "黃寶石", Kind = "misc" });
            pack.Items.Add(new ItemTemplate { Id = "diamond", Name = "Diamond", Zh = "鑽石", Kind = "misc" });
        }

        private static ItemTemplate Scroll(string id, string name, string zh, string kind, string enchantId, string gear)
        {
            return new ItemTemplate
            {
                Id = id,
                Name = name,
                Zh = zh,
                Kind = "misc",
                ScrollKind = kind,
                ScrollEnchantId = enchantId,
                ScrollGear = gear
            };
        }

        public MonsterSpawn Spawn(NpcPlacement placement, int depth)
        {
            var template = FindTemplate(placement.TemplateId) ?? new NpcTemplate { Id = placement.TemplateId, Name = placement.TemplateId };
            var level = depth < 1 ? 1 : depth;
            var hp = template.Hp + template.HpPerDepth * (template.HpPerDepth == 1 ? level : level);
            if (template.HpPerDepth == 2)
            {
                hp = template.Hp + template.HpPerDepth * level;
            }
            else
            {
                hp = template.Hp + template.HpPerDepth * level;
            }

            var atk = template.Atk + (template.AtkPerDepth > 0 ? level / 2 : 0);
            if (string.Equals(template.Id, "goblin", StringComparison.OrdinalIgnoreCase))
            {
                hp = 12 + level;
                atk = 5 + level / 2;
            }
            else if (string.Equals(template.Id, "slime", StringComparison.OrdinalIgnoreCase))
            {
                hp = 10 + level;
                atk = 4;
            }
            else if (string.Equals(template.Id, "skeleton", StringComparison.OrdinalIgnoreCase))
            {
                hp = 16 + level * 2;
                atk = 7 + level / 2;
            }
            else
            {
                hp = template.Hp + template.HpPerDepth * level;
                atk = template.Atk + template.AtkPerDepth * (level / 2);
            }

            var name = string.IsNullOrWhiteSpace(placement.Name) ? template.Name : placement.Name;
            return new MonsterSpawn
            {
                PlacementId = placement.Id,
                TemplateId = template.Id,
                Name = name,
                Kind = template.IsMonster ? "monster" : "npc",
                Hp = hp,
                MaxHp = hp,
                Atk = atk,
                Def = template.Def,
                Spd = template.Spd,
                MoveRange = template.MoveRange,
                AttackRange = template.AttackRange,
                Depth = level,
                Level = template.Level > 0 ? template.Level : 0,
                Aggressive = template.Aggressive && template.IsMonster,
                Elite = template.Elite,
                Aliases = template.Aliases ?? new List<string>(),
                ZhName = template.Zh ?? ""
            };
        }
    }

    public interface IContentStore
    {
        ContentPack Load();
        void SavePlacements(IList<NpcPlacement> placements);
        void SaveRooms(IList<RoomOverride> rooms);
    }

    public sealed class AskRequest
    {
        public string Id { get; set; } = "";
        public string Ts { get; set; } = "";
        public string Player { get; set; } = "";
        public string Text { get; set; } = "";
        public string Map { get; set; } = "";
        public int X { get; set; }
        public int Y { get; set; }
        public int Level { get; set; }
        public int Hp { get; set; }
    }

    public interface IAssistantBridge
    {
        string Ask(AskRequest request);
    }
}
