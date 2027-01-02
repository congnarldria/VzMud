using System.Collections.Generic;

namespace Game.Core
{
    /// <summary>One custom phone button saved on the character.</summary>
    public sealed class CustomButton
    {
        public string Id { get; set; } = "";
        public string Label { get; set; } = "";
        public string Command { get; set; } = "";
        public string Color { get; set; } = "";
        public string Size { get; set; } = "md";
        public string Page { get; set; } = "Main";
        public int Order { get; set; }
    }

    /// <summary>One tappable action. Command is empty when a second target is required.</summary>
    public sealed class PlayAction
    {
        public string Id { get; set; } = "";
        public string En { get; set; } = "";
        public string Zh { get; set; } = "";
        public string Command { get; set; } = "";
        public bool NeedsTarget { get; set; }
        public string TargetKind { get; set; } = "";
        public string CommandPrefix { get; set; } = "";
    }

    /// <summary>One room entity the phone client can tap.</summary>
    public sealed class PlayEntity
    {
        public string Ref { get; set; } = "";
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Kind { get; set; } = "";
        public string Color { get; set; } = "";
        public string Status { get; set; } = "";
        public List<PlayAction> Actions { get; set; } = new List<PlayAction>();
    }

    public sealed class PlayBuildingAction
    {
        public string Id { get; set; } = "";
        public string En { get; set; } = "";
        public string Zh { get; set; } = "";
        public string Command { get; set; } = "";
        public string Usage { get; set; } = "";
        public string Panel { get; set; } = "";
        public string DetailEn { get; set; } = "";
        public string DetailZh { get; set; } = "";
        public List<PlayBuildingAction> Choices { get; set; } = new List<PlayBuildingAction>();
    }

    public sealed class PlayBuilding
    {
        public string Id { get; set; } = "";
        public string Room { get; set; } = "";
        public string Name { get; set; } = "";
        public List<PlayBuildingAction> Actions { get; set; } = new List<PlayBuildingAction>();
        public PlayBuildingAction? Leave { get; set; }
    }

    public sealed class PlayExit

    {
        public string Dir { get; set; } = "";
        public string Label { get; set; } = "";
    }

    public sealed class PlayItem
    {
        public string Ref { get; set; } = "";
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Kind { get; set; } = "";
        public bool Equipped { get; set; }
        public List<PlayAction> Actions { get; set; } = new List<PlayAction>();
    }

    public sealed class PlayShopGood
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public int Price { get; set; }
        public string Markup { get; set; } = "";
        public string Command { get; set; } = "";
        public bool NeedsConfirmation { get; set; }
        public string ConfirmCommand { get; set; } = "";
    }

    public sealed class PlayTrainer
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string ClassId { get; set; } = "";
        public string Summary { get; set; } = "";
    }

    /// <summary>
    /// Structured phone context. Telnet stays text-only. The web client uses this
    /// so a player can act by tapping.
    /// </summary>
    public sealed class PlayContext
    {
        public string Lang { get; set; } = "en";
        public string Room { get; set; } = "";
        public string Score { get; set; } = "";
        public string LastTarget { get; set; } = "";
        public bool InCombat { get; set; }
        public bool InShop { get; set; }
        public bool InvitePending { get; set; }
        public int Hp { get; set; }
        public int MaxHp { get; set; }
        public int Gold { get; set; }
        public List<PlayEntity> Entities { get; set; } = new List<PlayEntity>();
        public List<PlayExit> Exits { get; set; } = new List<PlayExit>();
        public List<PlayItem> Inventory { get; set; } = new List<PlayItem>();
        public List<PlayShopGood> Shop { get; set; } = new List<PlayShopGood>();
        public List<PlayShopGood> Sell { get; set; } = new List<PlayShopGood>();
        public List<PlayTrainer> Trainers { get; set; } = new List<PlayTrainer>();
        public List<CustomButton> Buttons { get; set; } = new List<CustomButton>();
        public List<string> IgnoredWords { get; set; } = new List<string>();
        public bool IgnoreQuiet { get; set; }
        public List<string> Phrases { get; set; } = new List<string>();
        public PlayBuilding? Building { get; set; }
        public List<PlayItem> GearTargets { get; set; } = new List<PlayItem>();
        public List<PlayEntity> People { get; set; } = new List<PlayEntity>();
        public List<WebEntity> ContextEntities { get; set; } = new List<WebEntity>();
        // NPCs already tappable in the latest web description of the current room.
        public List<string> DescribedNpcRefs { get; set; } = new List<string>();
        /// <summary>First-person grid view computed for this player (web client).</summary>
        public FirstPersonView? FirstPerson { get; set; }
    }
}
