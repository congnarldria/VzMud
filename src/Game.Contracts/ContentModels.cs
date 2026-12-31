using System;
using System.Collections.Generic;

namespace Game.Core
{
    public sealed class NpcTemplate
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Kind { get; set; } = "monster";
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

    public sealed class WorldSettings
    {
        public int CorpseDecaySeconds { get; set; } = 180;
        public int DefaultRespawnSeconds { get; set; } = 60;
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
        public string Kind { get; set; } = "potion";
        public int AtkBonus { get; set; }
        public int DefBonus { get; set; }
        public int HealAmount { get; set; }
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
        public bool Custom { get; set; }
    }

    public sealed class ShopEntry
    {
        public string ItemId { get; set; } = "";
        public int Price { get; set; }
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
                Id = "goblin", Name = "Goblin", Kind = "monster",
                Hp = 12, HpPerDepth = 1, Atk = 5, AtkPerDepth = 1, Def = 1, Spd = 5, Aggressive = true,
                RespawnSeconds = 60, GoldMin = 3, GoldMax = 8, GoldChance = 0.85,
                Aliases = new List<string> { "goblin" },
                Drops = new List<DropEntry>
                {
                    new DropEntry { ItemId = "rag", Chance = 0.55, MinCount = 1, MaxCount = 2 },
                    new DropEntry { ItemId = "potion", Chance = 0.25, MinCount = 1, MaxCount = 1 },
                    new DropEntry { ItemId = "goblin-ear", Chance = 0.18, MinCount = 1, MaxCount = 1 },
                    new DropEntry { ItemId = "rusty-dagger", Chance = 0.12, MinCount = 1, MaxCount = 1 },
                    new DropEntry { ItemId = "silver-ring", Chance = 0.03, MinCount = 1, MaxCount = 1 }
                }
            });
            pack.Templates.Add(new NpcTemplate
            {
                Id = "slime", Name = "Slime", Kind = "monster",
                Hp = 10, HpPerDepth = 1, Atk = 4, Def = 2, Spd = 3, Aggressive = true,
                RespawnSeconds = 60, GoldMin = 2, GoldMax = 6, GoldChance = 0.7,
                Aliases = new List<string> { "slime" },
                Drops = new List<DropEntry>
                {
                    new DropEntry { ItemId = "slime-gel", Chance = 0.7, MinCount = 1, MaxCount = 2 },
                    new DropEntry { ItemId = "potion", Chance = 0.2, MinCount = 1, MaxCount = 1 },
                    new DropEntry { ItemId = "mana-draught", Chance = 0.08, MinCount = 1, MaxCount = 1 },
                    new DropEntry { ItemId = "emerald", Chance = 0.02, MinCount = 1, MaxCount = 1 }
                }
            });
            pack.Templates.Add(new NpcTemplate
            {
                Id = "skeleton", Name = "Skeleton", Kind = "monster",
                Hp = 16, HpPerDepth = 2, Atk = 7, AtkPerDepth = 1, Def = 3, Spd = 4, Aggressive = true,
                RespawnSeconds = 240, GoldMin = 6, GoldMax = 14, GoldChance = 0.9,
                Aliases = new List<string> { "skeleton" },
                Drops = new List<DropEntry>
                {
                    new DropEntry { ItemId = "bone", Chance = 0.65, MinCount = 1, MaxCount = 3 },
                    new DropEntry { ItemId = "potion", Chance = 0.3, MinCount = 1, MaxCount = 1 },
                    new DropEntry { ItemId = "leather-cap", Chance = 0.15, MinCount = 1, MaxCount = 1 },
                    new DropEntry { ItemId = "sword", Chance = 0.08, MinCount = 1, MaxCount = 1 },
                    new DropEntry { ItemId = "bone-charm", Chance = 0.06, MinCount = 1, MaxCount = 1 }
                }
            });
            pack.Templates.Add(new NpcTemplate
            {
                Id = "person", Name = "Townsperson", Kind = "npc",
                Hp = 20, Atk = 1, Def = 0, Spd = 3, Aggressive = false,
                RespawnSeconds = 60,
                Aliases = new List<string> { "person", "npc", "townsperson" }
            });
            pack.Placements.Add(new NpcPlacement { Id = "goblin-1", TemplateId = "goblin", MapId = "dungeon:1", X = 3, Y = 1 });
            pack.Placements.Add(new NpcPlacement { Id = "slime-1", TemplateId = "slime", MapId = "dungeon:1", X = 1, Y = 5 });
            pack.Placements.Add(new NpcPlacement { Id = "skeleton-1", TemplateId = "skeleton", MapId = "dungeon:1", X = 9, Y = 11 });
            pack.Items.Add(new ItemTemplate { Id = "potion", Name = "Potion", Kind = "potion", HealAmount = 12 });
            pack.Items.Add(new ItemTemplate { Id = "sword", Name = "Shortsword", Kind = "weapon", AtkBonus = 2 });
            pack.Items.Add(new ItemTemplate { Id = "rag", Name = "Torn Rag", Kind = "misc" });
            pack.Items.Add(new ItemTemplate { Id = "slime-gel", Name = "Slime Gel", Kind = "misc" });
            pack.Items.Add(new ItemTemplate { Id = "bone", Name = "Bone Shard", Kind = "misc" });
            pack.Items.Add(new ItemTemplate { Id = "goblin-ear", Name = "Goblin Ear", Kind = "misc" });
            pack.Items.Add(new ItemTemplate { Id = "rusty-dagger", Name = "Rusty Dagger", Kind = "weapon", AtkBonus = 1 });
            pack.Items.Add(new ItemTemplate { Id = "leather-cap", Name = "Leather Cap", Kind = "armor", DefBonus = 1 });
            pack.Items.Add(new ItemTemplate { Id = "mana-draught", Name = "Mana Draught", Kind = "potion", HealAmount = 18 });
            pack.Items.Add(new ItemTemplate { Id = "silver-ring", Name = "Silver Ring", Kind = "misc" });
            pack.Items.Add(new ItemTemplate { Id = "bone-charm", Name = "Bone Charm", Kind = "armor", DefBonus = 2 });
            pack.Items.Add(new ItemTemplate { Id = "emerald", Name = "Cloudy Emerald", Kind = "misc" });
            pack.Shop.Add(new ShopEntry { ItemId = "potion", Price = 10 });
            pack.Colors = ColorScheme.CreateDefault();
            pack.World = new WorldSettings { CorpseDecaySeconds = 180, DefaultRespawnSeconds = 60 };
            pack.Rooms.Add(new RoomOverride
            {
                MapId = "town", Room = "square", Name = "Town Square",
                Description = "A square busy with adventurers. North is the tavern, east is the dungeon gate, south is the arena.",
                Exits = "north (tavern), east (dungeon gate), south (arena)"
            });
            pack.Rooms.Add(new RoomOverride
            {
                MapId = "town", Room = "tavern", Name = "Tavern",
                Description = "The hearth is warm. The keeper polishes a mug. Type rest, or buy potion.",
                Exits = "south (square)"
            });
            pack.Rooms.Add(new RoomOverride
            {
                MapId = "town", Room = "gate", Name = "Dungeon Gate",
                Description = "A huge stone door leads underground. Type enter to start exploring.",
                Exits = "west (square)"
            });
            pack.Rooms.Add(new RoomOverride
            {
                MapId = "town", Room = "arena", Name = "Arena",
                Description = "Old sword marks scar the sand. Type challenge <name> to fight in real time.",
                Exits = "north (square)"
            });
            pack.Rooms.Add(new RoomOverride
            {
                MapId = "arena", X = 2, Y = 2, Name = "Arena",
                Description = "Old sword marks scar the sand. Type challenge <name> to fight in real time."
            });
            return pack;
        }

        public string? Validate()
        {
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < Templates.Count; i++)
            {
                var t = Templates[i];
                if (string.IsNullOrWhiteSpace(t.Id) || string.IsNullOrWhiteSpace(t.Name))
                {
                    return "Each NPC template needs an id and a name.";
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
                if (string.IsNullOrWhiteSpace(Items[i].Id) || string.IsNullOrWhiteSpace(Items[i].Name))
                {
                    return "Each item needs an id and a name.";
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

            if (World.CorpseDecaySeconds < 1)
            {
                return "corpseDecaySeconds must be at least 1.";
            }

            if (World.DefaultRespawnSeconds < 1)
            {
                return "defaultRespawnSeconds must be at least 1.";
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
                Aggressive = template.Aggressive && template.IsMonster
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
