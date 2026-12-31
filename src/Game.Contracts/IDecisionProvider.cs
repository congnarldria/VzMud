namespace Game.Core
{
    /// <summary>Manual, local auto, and AI_BYOK all emit the same ActionCommand.</summary>
    public interface IDecisionProvider
    {
        ControlMode Mode { get; }

        ActionCommand Decide(DecisionContext context);
    }
}
