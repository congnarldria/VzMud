namespace Game.Core
{
    /// <summary>三段式操作模式：手操、本地掛機、自帶金鑰 AI。</summary>
    public enum ControlMode
    {
        Manual = 0,
        LocalAuto = 1,
        AiByok = 2
    }

    /// <summary>羅盤方向。與地城網格座標一致：北為 Y-1。</summary>
    public enum Direction
    {
        North = 0,
        East = 1,
        South = 2,
        West = 3
    }

    /// <summary>統一行動指令種類。Manual / LocalAuto / AI_BYOK 都產出此列舉。</summary>
    public enum ActionType
    {
        Unknown = 0,
        Look,
        Help,
        Status,
        Inventory,
        Who,
        Map,
        Say,
        Quit,
        MoveCompass,
        Forward,
        Back,
        TurnLeft,
        TurnRight,
        EnterDungeon,
        LeaveDungeon,
        OpenChest,
        UnlockChest,
        Cast,
        Socket,
        Unsocket,
        Read,
        Chance,
        Rescue,
        Pickup,
        Equip,
        UseItem,
        Rest,
        BuyPotion,
        Sell,
        PartyInvite,
        PartyAccept,
        PartyDecline,
        PartyLeave,
        PartyStatus,
        Attack,
        BattleMove,
        BattleWait,
        ArenaChallenge,
        SetAuto,
        SetManual,
        SetAi,
        SetAiConfig,
        SetLang,
        Score,
        Hp,
        Drop,
        Give,
        Wield,
        Unwield,
        Wear,
        Remove,
        Tell,
        Reply,
        Chat,
        Emote,
        Follow,
        PartyJoin,
        PartyDisband,
        ShopList,
        Alias,
        History,
        Go,
        Flee,
        Here,
        Npc,
        Desc,
        Reload,
        Ask,
        Color,
        ReloadCode,
        Debug,
        Talk,
        ClassAdmin,
        Button,
        Prompt,
        Eat,
        PartyChat,
        Search,
        OpenDoor,
        CloseDoor,
        UnlockDoor,
        Disarm,
        Mark,
        Afk,
        Shutdown,
        Profile,
        Describe,
        Guild,
        Affiliation,
        Tracks,
        Scry,
        SkillInfo,
        Skills,
        Learn,
        Train,
        Apprentice,
        Summon,
        DumpPlacements,
        Stabilize,
        Consider,
        Track,
        Feed,
        TurnAround,
        AutoWalk
    }

    public enum AreaKind
    {
        Town = 0,
        Dungeon = 1
    }

    public enum TownRoom
    {
        Square = 0,
        Tavern = 1,
        DungeonGate = 2,
        Arena = 3,
        Hall = 4,
        Tower = 5,
        Alley = 6,
        Temple = 7,
        Lodge = 8,
        Stage = 9
    }

    public enum TileKind
    {
        Wall = 0,
        Floor = 1,
        Start = 2,
        Exit = 3,
        Chest = 4
    }

    public enum ItemKind
    {
        Weapon = 0,
        Armor = 1,
        Potion = 2,
        Misc,
        Food = 3
    }

    public enum BattlePhase
    {
        Player = 0,
        Enemy = 1,
        Ended = 2,
        Fighting = 3
    }

    public enum BattleSide
    {
        Party = 0,
        Foe = 1
    }

    public enum MessageScope
    {
        Self = 0,
        Party = 1,
        Tile = 2,
        All = 3,
        OthersOnTile = 4
    }
}
