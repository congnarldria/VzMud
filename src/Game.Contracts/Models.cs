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
        public int RequiredLevel { get; set; }
        public int Depth { get; set; }
        public string Source { get; set; } = "local";
        public List<AppliedModifier> Modifiers { get; set; } = new List<AppliedModifier>();
        public List<AppliedEnchantment> Enchantments { get; set; } = new List<AppliedEnchantment>();
        public int SocketCount { get; set; }
        public List<string> Sockets { get; set; } = new List<string>();
        public string GemId { get; set; } = "";
        public string GemTier { get; set; } = "";
        public string QualityId { get; set; } = "";
        public int UpgradeLevel { get; set; }
        public string ScrollKind { get; set; } = "";
        public string ScrollEnchantId { get; set; } = "";
        public string ScrollGear { get; set; } = "";
        public string ZhName { get; set; } = "";
        public int BaseAtkBonus { get; set; }
        public int BaseDefBonus { get; set; }
        public int BaseHealAmount { get; set; }
        public bool BasesStored { get; set; }
        public bool EffectsRolled { get; set; }
        public int SpawnRollVersion { get; set; }
        public bool Warped { get; set; }
        public bool Anomaly { get; set; }
        public ItemQuirkyProperty? QuirkyProperty { get; set; }
        /// <summary>Anomaly skills. Present only while the item is Anomaly.</summary>
        public List<string> Skills { get; set; } = new List<string>();
        public string GearType { get; set; } = "";
        /// <summary>Class ids or line tokens such as warrior-line. Empty means unrestricted.</summary>
        public List<string> Classes { get; set; } = new List<string>();
        /// <summary>Restriction before an Anomaly roll. Rescue restores this list.</summary>
        public List<string> OriginalClasses { get; set; } = new List<string>();
        public double ValueMul { get; set; } = 1;
        public double DurabilityMul { get; set; } = 1;
        public bool RequirementsSet { get; set; }
        public int ReqLevel { get; set; }
        public int ReqStr { get; set; }
        public int ReqDex { get; set; }
        public int ReqCon { get; set; }
        public int ReqInt { get; set; }
        public int ReqWis { get; set; }
        public int ReqLuk { get; set; }

        public Item Clone()
        {
            var clone = new Item
            {
                Id = Id,
                Name = Name,
                ShortId = ShortId,
                Kind = Kind,
                AtkBonus = AtkBonus,
                DefBonus = DefBonus,
                HealAmount = HealAmount,
                Depth = Depth,
                Source = Source,
                ValueMul = ValueMul,
                DurabilityMul = DurabilityMul,
                SocketCount = SocketCount,
                GemId = GemId,
                GemTier = GemTier,
                QualityId = QualityId,
                UpgradeLevel = UpgradeLevel,
                ScrollKind = ScrollKind,
                ScrollEnchantId = ScrollEnchantId,
                ScrollGear = ScrollGear,
                ZhName = ZhName,
                BaseAtkBonus = BaseAtkBonus,
                BaseDefBonus = BaseDefBonus,
                BaseHealAmount = BaseHealAmount,
                BasesStored = BasesStored,
                EffectsRolled = EffectsRolled,
                SpawnRollVersion = SpawnRollVersion,
                Warped = Warped,
                Anomaly = Anomaly,
                GearType = GearType,
                RequirementsSet = RequirementsSet,
                ReqLevel = ReqLevel,
                ReqStr = ReqStr,
                ReqDex = ReqDex,
                ReqCon = ReqCon,
                ReqInt = ReqInt,
                ReqWis = ReqWis,
                ReqLuk = ReqLuk,
                Skills = new List<string>(),
                Classes = new List<string>(),
                OriginalClasses = new List<string>(),
                Modifiers = new List<AppliedModifier>(),
                Enchantments = new List<AppliedEnchantment>(),
                Sockets = new List<string>()
            };
            if (Modifiers != null)
            {
                for (var i = 0; i < Modifiers.Count; i++)
                {
                    clone.Modifiers.Add(new AppliedModifier { Id = Modifiers[i].Id, Revealed = Modifiers[i].Revealed });
                }
            }

            if (Enchantments != null)
            {
                for (var i = 0; i < Enchantments.Count; i++)
                {
                    clone.Enchantments.Add(new AppliedEnchantment { Id = Enchantments[i].Id, Power = Enchantments[i].Power });
                }
            }

            if (Sockets != null)
            {
                clone.Sockets.AddRange(Sockets);
            }

            if (Skills != null)
            {
                clone.Skills.AddRange(Skills);
            }

            if (Classes != null)
            {
                clone.Classes.AddRange(Classes);
            }

            if (OriginalClasses != null)
            {
                clone.OriginalClasses.AddRange(OriginalClasses);
            }

            return clone;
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
        public int Mana { get; set; } = 20;
        public int MaxMana { get; set; } = 20;
        public int GearHpBonus { get; set; }
        public string ClassId { get; set; } = "passerby";
        public bool ClassJoined { get; set; }
        public bool StatsReady { get; set; }
        public int Str { get; set; }
        public int Dex { get; set; }
        public int Con { get; set; }
        public int Intel { get; set; }
        public int Wis { get; set; }
        public int Luk { get; set; }
        public int Deaths { get; set; }
        public bool StartReady { get; set; }
        public int StartStr { get; set; }
        public int StartDex { get; set; }
        public int StartCon { get; set; }
        public int StartIntel { get; set; }
        public int StartWis { get; set; }
        public int StartLuk { get; set; }
        /// <summary>Class id active when each level above 1 was gained. Death reverse-rolls with that class.</summary>
        public List<LevelGainRecord> GrowthHistory { get; set; } = new List<LevelGainRecord>();
        /// <summary>Custom phone buttons. Saved on the character so they follow the player.</summary>
        public List<CustomButton> Buttons { get; set; } = new List<CustomButton>();
        public List<ActiveStatus> Statuses { get; set; } = new List<ActiveStatus>();
        public List<Item> Inventory { get; set; } = new List<Item>();
        public Item? Weapon { get; set; }
        public Item? Armor { get; set; }
        public AreaKind Area { get; set; } = AreaKind.Town;
        public TownRoom TownRoom { get; set; } = TownRoom.Square;
        public TownRoom? BuildingEntrance { get; set; }
        public TownRoom? BuildingEnteredFrom { get; set; }
        public List<BuildingVisit> BuildingHistory { get; set; } = new List<BuildingVisit>();
        /// <summary>Last map id, for example town, arena, or dungeon:1.</summary>
        public string MapId { get; set; } = "";
        public string TownMapId { get; set; } = MapIds.Town;
        public int TownGridVersion { get; set; }
        public int X { get; set; } = 1;
        public int Y { get; set; } = 1;
        public Direction Facing { get; set; } = Direction.North;
        public ControlMode Mode { get; set; } = ControlMode.Manual;
        public int DeepestDepth { get; set; } = 1;
        public List<string> ExploredKeys { get; set; } = new List<string>();
        public string Lang { get; set; } = "en";
        public bool ColorEnabled { get; set; } = true;
        public List<string> IgnoredWords { get; set; } = new List<string>();
        public bool IgnoreQuiet { get; set; } = false;
        public HashSet<string> DiscoveredSecrets { get; set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public string FactionId { get; set; } = "";
        public string NationId { get; set; } = "";
        public string GuildId { get; set; } = "";
        public string Title { get; set; } = "";
        public string Bio { get; set; } = "";
        public long LastSeenMs { get; set; }
        public bool PermanentClass { get; set; }
        public Dictionary<string, int> SkillLevels { get; set; } = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> RevealedMysterySkills { get; set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, int> SkillInsightStacks { get; set; } = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public string TimeZoneId { get; set; } = "Asia/Taipei";
        public string PromptFormat { get; set; } = "<HP %h/%H MP %m/%M EXP %x>";
        public Dictionary<string, string> Aliases { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public int TotalAtk
        {
            get { return BaseAtk + AffinityCatalogLive.Current.EffectiveAtk(this, Weapon); }
        }

        public int TotalDef
        {
            get { return BaseDef + AffinityCatalogLive.Current.EffectiveDef(this, Armor); }
        }

        public static Character CreateNew(string name)
        {
            var c = new Character { Name = name, Lang = "en", ClassId = "passerby", ClassJoined = false };
            CharacterStats.ApplyStart(c);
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
        /// <summary>Creature level; zero falls back to the template or dungeon depth.</summary>
        public int Level { get; set; } = 0;
        /// <summary>When the server aggro switch is on, this monster starts a fight on sight.</summary>
        public bool Aggressive { get; set; } = true;
        public bool Elite { get; set; }
        public int SpawnRollVersion { get; set; }
        public FeedingState? Feeding { get; set; }
        public List<AppliedModifier> Modifiers { get; set; } = new List<AppliedModifier>();
        public List<ActiveStatus> Statuses { get; set; } = new List<ActiveStatus>();
        public List<string> Aliases { get; set; } = new List<string>();
        public string ZhName { get; set; } = "";
    }

    public sealed class DungeonTile
    {
        public int X { get; set; }
        public int Y { get; set; }
        public TileKind Kind { get; set; } = TileKind.Wall;
        public int Depth { get; set; } = 1;
        public bool ChestOpened { get; set; }
        public List<Chest> Chests { get; set; } = new List<Chest>();
        public List<ActiveTileEffect> TileEffects { get; set; } = new List<ActiveTileEffect>();
        public List<TileStateInstance> States { get; set; } = new List<TileStateInstance>();
        public List<TileTrace> Traces { get; set; } = new List<TileTrace>();
        public List<MonsterSpawn> Monsters { get; set; } = new List<MonsterSpawn>();
        public List<Item> GroundItems { get; set; } = new List<Item>();
        public int GroundGold { get; set; }
        public List<Corpse> Corpses { get; set; } = new List<Corpse>();
        public string Description { get; set; } = "";

        public bool HasUnopenedChest
        {
            get
            {
                for (var i = 0; i < Chests.Count; i++)
                {
                    if (!Chests[i].Opened)
                    {
                        return true;
                    }
                }

                return Kind == TileKind.Chest && Chests.Count == 0 && !ChestOpened;
            }
        }

        public void SyncChestFlag()
        {
            ChestOpened = Chests.Count > 0 && !HasUnopenedChest;
        }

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

    /// <summary>A fixed room container. Contents stay hidden until the chest is opened.</summary>
    public sealed class Chest
    {
        public string Id { get; set; } = "chest";
        public string Name { get; set; } = "";
        public bool Opened { get; set; }
        public bool Unlocked { get; set; }
        public bool TrapSprung { get; set; }
        public bool ModifiersRolled { get; set; }
        public int SpawnRollVersion { get; set; }
        public List<AppliedModifier> Modifiers { get; set; } = new List<AppliedModifier>();
        public List<Item> Items { get; set; } = new List<Item>();
        public int Gold { get; set; }
        public long OpenedAtMs { get; set; }

        public bool IsEmpty
        {
            get { return Gold <= 0 && (Items == null || Items.Count == 0); }
        }
    }

    /// <summary>Monster corpse left after a kill. Loot is rolled on the server and decays later.</summary>
    public sealed class Corpse
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string TemplateId { get; set; } = "";
        public string PlacementId { get; set; } = "";
        public string Name { get; set; } = "";
        public List<AppliedModifier> Modifiers { get; set; } = new List<AppliedModifier>();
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
        public int SpawnRollVersion { get; set; }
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
        public int Level { get; set; }
        public int Power { get; set; }
        public bool ConcealedNpc { get; set; }
        public string ConcealedZhName { get; set; } = "";
        public List<AppliedModifier> Modifiers { get; set; } = new List<AppliedModifier>();
        public List<ActiveStatus> Statuses { get; set; } = new List<ActiveStatus>();
        public List<AppliedEnchantment> Enchantments { get; set; } = new List<AppliedEnchantment>();
        public List<AppliedEnchantment> ArmorEnchantments { get; set; } = new List<AppliedEnchantment>();
        public List<string> WeaponSockets { get; set; } = new List<string>();
        public List<string> ArmorSockets { get; set; } = new List<string>();
        public List<string> Skills { get; set; } = new List<string>();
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
        public OutmatchedConfig? Outmatched { get; set; }
        /// <summary>Town room containing this monster battle; null for dungeon battles.</summary>
        public TownRoom? TownLocation { get; set; }
        public string ProvokedNpcPlacementId { get; set; } = "";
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
        public List<string> AutoWalkSteps { get; set; } = new List<string>();
        public string? AutoWalkTarget { get; set; }
        public List<string> History { get; set; } = new List<string>();
        public long LastAskMs { get; set; }
        public string LastTarget { get; set; } = "";
        public long LastInputMs { get; set; }
        public bool IsAfk { get; set; }
        public string AfkMessage { get; set; } = "";
        public bool IsLinkDead { get; set; }
        public long LinkDeadSinceMs { get; set; }
        public int LinkDeadGraceSeconds { get; set; }
        public bool PassingThrough { get; set; }
        /// <summary>Counts wall bumps so clients can flash bump feedback.</summary>
        public int BumpSerial { get; set; }
        public long PassingThroughSinceMs { get; set; }
        public int PassingThroughFromX { get; set; }
        public int PassingThroughFromY { get; set; }
        public long ReturnCastCompletesAtMs { get; set; }
        public bool ReturnCastIncludeParty { get; set; }
        public List<ActiveSenseBuff> ActiveSenses { get; set; } = new List<ActiveSenseBuff>();
        public Dictionary<string, long> SenseCooldowns { get; set; } = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        public long SteadyRitualExpiresAtMs { get; set; }
        public int SteadyRitualLevel { get; set; }
        public long SteadyRitualCooldownUntilMs { get; set; }
        public string PendingApprenticeClassId { get; set; } = "";
        public List<CompanionInstance> Companions { get; set; } = new List<CompanionInstance>();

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
        /// <summary>Only explicitly marked messages from others or ambient broadcasts can be filtered.</summary>
        public bool Filterable { get; set; }
        public string Sender { get; set; } = "";
        public bool IsTell { get; set; }

        public void MarkFilterable(string sender, bool isTell = false)
        {
            Filterable = true;
            Sender = sender ?? "";
            IsTell = isTell;
        }
    }

    public sealed class CommandResult
    {
        public bool Ok { get; set; } = true;
        public List<GameMessage> Messages { get; set; } = new List<GameMessage>();
        public bool Disconnect { get; set; }
        public string ExecutedCommand { get; set; } = "";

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
    public sealed class BuildingVisit
    {
        public TownRoom Entrance { get; set; }
        public TownRoom EnteredFrom { get; set; }
    }
}
