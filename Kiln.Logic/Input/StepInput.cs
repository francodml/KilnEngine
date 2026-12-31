namespace Kiln.Logic.InputModule;

/// <summary>
/// Everything one step receives from outside the simulation: the input frame and the intents
/// (§2, §9, D018).
/// </summary>
/// <remarks>
/// Immutable once published: the array is never written after construction. One per step, and
/// it is the replay record: feeding a simulation the same sequence of step inputs reproduces
/// the run. Host control (time scale, suspend, shutdown) is never part of it.
/// </remarks>
public sealed record StepInput(InputFrame Frame, Intent[] Intents)
{
    /// <summary>A step input with no device state and no intents.</summary>
    public static StepInput Empty { get; } = new(InputFrame.Empty, []);
}
