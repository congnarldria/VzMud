using System;
using System.Collections.Generic;

namespace Game.Core
{
    /// <summary>Rules facade used by the host. Implementations live in the collectible plugin.</summary>
    public interface IGameWorld
    {
        HashSet<string> Admins { get; }
        HashSet<string> BotPlayers { get; }
        IDecisionProvider? AiProvider { get; set; }
        IContentStore? ContentStore { get; set; }
        IAssistantBridge? Bridge { get; set; }
        Action<string>? AdminNotice { get; set; }
        Func<string?>? CodeReload { get; set; }
        ContentPack Content { get; }
        int CombatIntervalMs { get; }

        CommandResult Join(Character character);
        CommandResult Leave(string name);
        CommandResult MarkLinkDead(string name);
        CommandResult ExecuteText(string name, string line);
        CommandResult TickCombat();
        CommandResult TickAuto();
        PlayerState? GetPlayer(string name);
        Character? ExportCharacter(string name);
        List<string> OnlineNames();
        MinimapSnapshot BuildSnapshot(string name);
        PlayContext BuildPlayContext(string name);
        string? ApplyContent(ContentPack pack);
        string FormatPrompt(string name);
    }

    /// <summary>Entry point loaded from Game.Rules.</summary>
    public interface IWebTownMap
    {
        void AttachWebTownMap(string name, MinimapSnapshot snap);
    }

    public interface IGameRulesPlugin
    {
        string? SelfCheck();
        IGameWorld Bind(WorldState state);
    }
}
