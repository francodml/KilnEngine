namespace Kiln.Logic.InputModule;

/// <summary>
/// A request that reaches the simulation from outside it and is not device input (§9): a UI
/// command, a tool request, a script request, a window lifecycle change.
/// </summary>
/// <remarks>
/// Payloads are game-defined: "place object" is not an engine concept, so a game derives its
/// own records from this one. Intents are per-step, immutable, and serializable: together with
/// the input frame they are the replay record (§2, D018). A step reads them through
/// <see cref="Input.Intents"/>.
/// TODO(§2): the serializer hook for replay lands with the replay tooling.
/// </remarks>
public abstract record Intent;

/// <summary>
/// The engine-defined intent for a change in the window's state (§1, §9, D034, KR-25).
/// </summary>
/// <remarks>
/// The host enqueues one per change and keeps ticking; what the change means (stop the game's
/// own clock, keep simulating, throttle) is game policy. It arrives through the replayable
/// channel because a game's reaction can change the world. It is an ordinary
/// <see cref="Intent"/>: engine-defined intents get no privileges over game-defined ones.
/// </remarks>
public sealed record WindowLifecycleIntent(WindowLifecycleChange Change) : Intent;

/// <summary>The window changes a <see cref="WindowLifecycleIntent"/> reports (§9, KR-25).</summary>
public enum WindowLifecycleChange
{
    FocusLost,
    FocusGained,
    Minimized,
    Restored,
}
