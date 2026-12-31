using System;

namespace Game.Core
{
    /// <summary>Collectible plugin entry. The host loads this type from Game.Rules.</summary>
    public sealed class RulesPlugin : IGameRulesPlugin
    {
        public string? SelfCheck()
        {
            try
            {
                var look = CommandParser.Parse("look");
                if (look.Type != ActionType.Look)
                {
                    return "Command parser self-check failed.";
                }

                var marked = ColorMarkup.Wrap("monster", "Goblin (goblin)");
                if (ColorMarkup.Strip(marked) != "Goblin (goblin)")
                {
                    return "Colour markup self-check failed.";
                }

                var pack = ContentPack.CreateBuiltIn();
                var error = pack.Validate();
                if (error != null)
                {
                    return error;
                }

                var state = new WorldState(1);
                var world = new GameWorld(state);
                world.Join(Character.CreateNew("SelfCheck"));
                var result = world.ExecuteText("SelfCheck", "look");
                if (result.Messages.Count == 0)
                {
                    return "World self-check produced no look text.";
                }

                return null;
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        public IGameWorld Bind(WorldState state)
        {
            return new GameWorld(state);
        }
    }
}
