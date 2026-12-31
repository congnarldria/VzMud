using System;
using System.Collections.Generic;

namespace Game.Core
{
    /// <summary>道具。數值由伺服器依地城深度設上限，客戶端不可改寫。</summary>
    public sealed class Item
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Name { get; set; } = "";
        public string ShortId { get; set; } = "";
        public ItemKind Kind { get; set; }
        public int AtkBonus { get; set; }
        public int DefBonus { get; set; }
        public int HealAmount { get; set; }
        public int Depth { get; set; }
        public string Source { get; set; } = "local";

        public Item Clone()
        {
            return new Item
            {
                Id = Id,
                Name = Name,
                ShortId = ShortId,
                Kind = Kind,
                AtkBonus = AtkBonus,
                DefBonus = DefBonus,
                HealAmount = HealAmount,
                Depth = Depth,
                Source = Source
            };
        }

        public string Describe()
        {
            return Describe("en");
        }

        public string Describe(string lang)
        {
            switch (Kind)
            {
                case ItemKind.Weapon:
                    return Loc.F(lang, "item.weapon", Name, AtkBonus);
                case ItemKind.Armor:
                    return Loc.F(lang, "item.armor", Name, DefBonus);
                case ItemKind.Potion:
                    return Loc.F(lang, "item.potionDesc", Name, HealAmount);
                case ItemKind.Misc:
                    return Name;
                default:
                    return Name;
            }
        }

        public bool Matches(string argument)
        {
            var text = (argument ?? "").Trim();
            if (text.Length == 0)
            {
                return false;
            }

            var parts = text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var prefix = parts.Length >= 2 ? string.Join(" ", parts, 0, parts.Length - 1) : text;
            if (!string.IsNullOrEmpty(ShortId) && ShortId.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return !string.IsNullOrEmpty(Name) && Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>角色持久化資料。戰鬥中的座標不寫進此物件。</summary>
    public sealed class Character
    {
        public string Name { get; set; } = "";
        public int Level { get; set; } = 1;
        public int Exp { get; set; }
        public int Hp { get; set; } = 36;
        public int MaxHp { get; set; } = 36;
        public int BaseAtk { get; set; } = 8;
        public int BaseDef { get; set; } = 3;
        public int Spd { get; set; } = 6;
        public int MoveRange { get; set; } = 2;
        public int AttackRange { get; set; } = 1;
        public int Gold { get; set; } = 30;
        public List<Item> Inventory { get; set; } = new List<Item>();
        public Item? Weapon { get; set; }
        public Item? Armor { get; set; }
        public AreaKind Area { get; set; } = AreaKind.Town;
        public TownRoom TownRoom { get; set; } = TownRoom.Square;
        /// <summary>Last map id, for example town, arena, or dungeon:1.</summary>
        public string MapId { get; set; } = "";
        public int X { get; set; } = 1;
        public int Y { get; set; } = 1;
        public Direction Facing { get; set; } = Direction.North;
        public ControlMode Mode { get; set; } = ControlMode.Manual;
        public int DeepestDepth { get; set; } = 1;
        public List<string> ExploredKeys { get; set; } = new List<string>();
        public string Lang { get; set; } = "en";
        public bool ColorEnabled { get; set; } = true;
        public Dictionary<string, string> Aliases { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public int TotalAtk
        {
            get { return BaseAtk + (Weapon != null ? Weapon.AtkBonus : 0); }
        }

        public int TotalDef
        {
            get { return BaseDef + (Armor != null ? Armor.DefBonus : 0); }
        }

        public static Character CreateNew(string name)
        {
            var c = new Character { Name = name, Lang = "en" };
            c.Inventory.Add(new Item
            {
                Name = Loc.T("en", "item.potion"),
                ShortId = "potion",
                Kind = ItemKind.Potion,
                HealAmount = 12,
                Depth = 1,
                Source = "local"
            });
            c.Inventory.Add(new Item
            {
                Name = Loc.T("en", "item.potion"),
                ShortId = "potion",
                Kind = ItemKind.Potion,
                HealAmount = 12,
                Depth = 1,
                Source = "local"
            });
            var starter = new Item
            {
                Name = Loc.T("en", "item.starter"),
                ShortId = "sword",
                Kind = ItemKind.Weapon,
                AtkBonus = 2,
                Depth = 1,
                Source = "local"
            };
            c.Inventory.Add(starter);
            c.Weapon = starter;
            return c;
        }

        public int ExpToNext()
        {
            return Level * 20;
        }
    }

    /// <summary>地城格子上的怪物配置（尚未進入戰鬥時）。</summary>
    public sealed class MonsterSpawn
    {
        public string PlacementId { get; set; } = "";
        public string TemplateId { get; set; } = "goblin";
        public string Name { get; set; } = "Goblin";
        public string Kind { get; set; } = "monster";
        public int Hp { get; set; }
        public int MaxHp { get; set; }
        public int Atk { get; set; }
        public int Def { get; set; }
        public int Spd { get; set; }
        public int MoveRange { get; set; } = 2;
        public int AttackRange { get; set; } = 1;
        public int Depth { get; set; } = 1;
        /// <summary>When the server aggro switch is on, this monster starts a fight on sight.</summary>
        public bool Aggressive { get; set; } = true;
    }

    public sealed class DungeonTile
    {
        public int X { get; set; }
        public int Y { get; set; }
        public TileKind Kind { get; set; } = TileKind.Wall;
        public int Depth { get; set; } = 1;
        public bool ChestOpened { get; set; }
        public List<MonsterSpawn> Monsters { get; set; } = new List<MonsterSpawn>();
        public List<Item> GroundItems { get; set; } = new List<Item>();
        public int GroundGold { get; set; }
        public List<Corpse> Corpses { get; set; } = new List<Corpse>();
        public string Description { get; set; } = "";

        public bool Walkable
        {
            get { return Kind != TileKind.Wall; }
        }

        public List<MonsterSpawn> Npcs { get; set; } = new List<MonsterSpawn>();

        public bool HasMonsters
        {
            get
            {
                for (var i = 0; i < Monsters.Count; i++)
                {
                    if (!string.Equals(Monsters[i].Kind, "npc", StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }

                return false;
            }
        }
    }

    /// <summary>Monster corpse left after a kill. Loot is rolled on the server and decays later.</summary>
    public sealed class Corpse
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string TemplateId { get; set; } = "";
        public string PlacementId { get; set; } = "";
        public string Name { get; set; } = "";
        public List<Item> Items { get; set; } = new List<Item>();
        public int Gold { get; set; }
        public long DecayAtMs { get; set; }
    }

    /// <summary>隊伍。成員必須站在同一格，且一格最多 4 人。</summary>
    public sealed class Party
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string LeaderName { get; set; } = "";
        public List<string> MemberNames { get; set; } = new List<string>();
        public string? PendingInviteFrom { get; set; }
    }

    public sealed class BattleUnit
    {
        public string Id { get; set; } = "";
        public string DisplayName { get; set; } = "";
        public string Glyph { get; set; } = "?";
        public string TemplateId { get; set; } = "";
        public string PlacementId { get; set; } = "";
        public BattleSide Side { get; set; }
        public string? OwnerPlayerName { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
        public int Hp { get; set; }
        public int MaxHp { get; set; }
        public int Atk { get; set; }
        public int Def { get; set; }
        public int Spd { get; set; }
        public int MoveRange { get; set; }
        public int AttackRange { get; set; }
        public bool HasMoved { get; set; }
        public bool HasActed { get; set; }
        public bool IsMonster { get; set; }
        public string? TargetId { get; set; }
        public long NextAttackMs { get; set; }
        public long NextItemMs { get; set; }
        public long NextFleeMs { get; set; }
        public long NextGearMs { get; set; }

        public bool Alive
        {
            get { return Hp > 0; }
        }
    }

    public sealed class BattleState
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public int Width { get; set; } = 8;
        public int Height { get; set; } = 6;
        public bool[,] Blocked { get; set; } = new bool[8, 6];
        public List<BattleUnit> Units { get; set; } = new List<BattleUnit>();
        public BattlePhase Phase { get; set; } = BattlePhase.Fighting;
        public bool IsArena { get; set; }
        public int TileX { get; set; }
        public int TileY { get; set; }
        public int Depth { get; set; } = 1;
        public List<string> PartyNames { get; set; } = new List<string>();
        public List<string> FoePlayerNames { get; set; } = new List<string>();
        public int TurnNumber { get; set; } = 1;
        public string? WinnerSide { get; set; }

        public BattleUnit? FindUnit(string id)
        {
            for (int i = 0; i < Units.Count; i++)
            {
                if (string.Equals(Units[i].Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    return Units[i];
                }
            }

            return null;
        }

        public BattleUnit? UnitAt(int x, int y)
        {
            for (int i = 0; i < Units.Count; i++)
            {
                var u = Units[i];
                if (u.Alive && u.X == x && u.Y == y)
                {
                    return u;
                }
            }

            return null;
        }

        public bool InBounds(int x, int y)
        {
            return x >= 0 && y >= 0 && x < Width && y < Height;
        }
    }

    /// <summary>線上玩家的執行期狀態。位置以伺服器為準。</summary>
    public sealed class PlayerState
    {
        public Character Character { get; set; } = new Character();
        public bool Online { get; set; }
        public string? PartyId { get; set; }
        public string? PendingInvitePartyId { get; set; }
        public string? BattleId { get; set; }
        public HashSet<string> Explored { get; set; } = new HashSet<string>();
        public string? AiBaseUrl { get; set; }
        public string? AiModel { get; set; }
        public bool HasAiKey { get; set; }
        public string? FollowTarget { get; set; }
        public string? LastTellFrom { get; set; }
        public List<string> History { get; set; } = new List<string>();
        public long LastAskMs { get; set; }

        public string Name
        {
            get { return Character.Name; }
        }
    }

    public sealed class GameMessage
    {
        public MessageScope Scope { get; set; } = MessageScope.Self;
        public string ActorName { get; set; } = "";
        public string Text { get; set; } = "";
    }

    public sealed class CommandResult
    {
        public bool Ok { get; set; } = true;
        public List<GameMessage> Messages { get; set; } = new List<GameMessage>();
        public bool Disconnect { get; set; }

        public void Add(string actor, string text, MessageScope scope = MessageScope.Self)
        {
            Messages.Add(new GameMessage { ActorName = actor, Text = text, Scope = scope });
        }
    }

    /// <summary>統一行動指令。三種操作模式都必須產出此結構，再交由引擎執行。</summary>
    public sealed class ActionCommand
    {
        public ActionType Type { get; set; } = ActionType.Unknown;
        public string Raw { get; set; } = "";
        public string Argument { get; set; } = "";
        public Direction? Compass { get; set; }
        public int? TargetX { get; set; }
        public int? TargetY { get; set; }
        public int Dx { get; set; }
        public int Dy { get; set; }
        public string DirToken { get; set; } = "";

        public static ActionCommand Of(ActionType type, string raw = "", string argument = "")
        {
            return new ActionCommand { Type = type, Raw = raw, Argument = argument };
        }
    }

    /// <summary>決策時可見的狀態摘要。不含其他玩家的隱藏資訊。</summary>
    public sealed class DecisionContext
    {
        public string PlayerName { get; set; } = "";
        public ControlMode Mode { get; set; }
        public AreaKind Area { get; set; }
        public TownRoom TownRoom { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
        public Direction Facing { get; set; }
        public int Hp { get; set; }
        public int MaxHp { get; set; }
        public bool InBattle { get; set; }
        public bool HasPotion { get; set; }
        public bool TileHasChest { get; set; }
        public bool TileHasLoot { get; set; }
        public bool TileHasMonsters { get; set; }
        public bool IsPartyLeader { get; set; }
        public List<string> VisibleExits { get; set; } = new List<string>();
        public BattleState? Battle { get; set; }
        public string? BattleUnitId { get; set; }
    }
}
