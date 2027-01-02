using System;
using System.Collections.Generic;

namespace Game.Core
{
    /// <summary>
    /// Host-owned world and player state. The rules plugin binds to this object
    /// so a code reload can replace handlers without dropping sessions.
    /// </summary>
    public sealed class WorldState
    {
        public AreaMap? GetAreaMap(string? mapId)
        {
            if (string.IsNullOrWhiteSpace(mapId) || string.Equals(mapId, MapIds.Town, StringComparison.OrdinalIgnoreCase))
                return Town;
            if (TownInteriors != null && TownInteriors.TryGetValue(mapId, out var interior))
                return interior;
            if (string.Equals(mapId, MapIds.Arena, StringComparison.OrdinalIgnoreCase))
                return Arena;
            return Town;
        }

        public WorldState(int seed = 20261231, IGameClock? clock = null, int combatIntervalMs = GameConstants.DefaultCombatIntervalMs, bool aggro = false)
        {
            Rng = new Random(seed);
            FeedingRng = new Random(unchecked(seed * 31 + 17));
            Clock = clock ?? new SystemGameClock();
            CombatIntervalMs = combatIntervalMs < 200 ? 200 : combatIntervalMs;
            AggroEnabled = aggro;
            Map = DungeonMap.CreateDefault();
            TownGrid = TownGridData.CreateDefault();
            Town = AreaMap.BuildTownAndInteriors(TownGrid, out var interiors);
            TownInteriors = interiors;
            Arena = TownInteriors.TryGetValue(MapIds.Arena, out var ar) ? ar : AreaMap.CreateArena();
            foreach (TownRoom room in Enum.GetValues(typeof(TownRoom)))
            {
                TownGround[room] = new List<Item>();
                TownGold[room] = 0;
            }
        }

        public object Sync { get; } = new object();
        public Random Rng { get; }
        public IGameClock Clock { get; }
        public Random FeedingRng { get; }
        public Dictionary<string, List<string>> NpcAllergyMemory { get; } =
            new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, PlayerState> Players { get; } =
            new Dictionary<string, PlayerState>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, Party> Parties { get; } = new Dictionary<string, Party>();
        public Dictionary<string, BattleState> Battles { get; } = new Dictionary<string, BattleState>();
        public Dictionary<TownRoom, List<Item>> TownGround { get; } = new Dictionary<TownRoom, List<Item>>();
        public Dictionary<TownRoom, int> TownGold { get; } = new Dictionary<TownRoom, int>();
        public DungeonMap Map { get; }
        public TownGridData TownGrid { get; set; }
        public AreaMap Town { get; set; }
        public Dictionary<string, AreaMap> TownInteriors { get; set; }
        public AreaMap Arena { get; set; }
        public int CombatIntervalMs { get; }
        public bool AggroEnabled { get; }
        public ContentPack Content { get; set; } = ContentPack.CreateBuiltIn();
        public List<MonsterSpawn> LiveNpcs { get; } = new List<MonsterSpawn>();
        public Dictionary<string, NpcPlacement> LivePlacement { get; } =
            new Dictionary<string, NpcPlacement>(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> Admins { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> BotPlayers { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, long> RespawnAt { get; } =
            new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> DeadPlacements { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public IDecisionProvider? AiProvider { get; set; }
        public IContentStore? ContentStore { get; set; }
        public IAssistantBridge? Bridge { get; set; }
        public Action<string>? AdminNotice { get; set; }
        public Func<string?>? CodeReload { get; set; }
        public bool ContentApplied { get; set; }
    }
}
