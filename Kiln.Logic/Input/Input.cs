namespace Kiln.Logic.InputModule;

/// <summary>
/// The single read path for everything that reaches a step from outside the simulation
/// (§9, D070).
/// </summary>
/// <remarks>
/// <para>
/// An ambient façade, not static state: it answers from the <see cref="StepContext"/> that
/// <c>Simulation.Step</c> opens, so it works from any system, any service a driver system calls,
/// and any helper, but only inside a step. Outside a step (the main thread, the render thread, a
/// stray task) it throws in debug builds and answers empty in release. It holds nothing between
/// steps.
/// </para>
/// <para>
/// It lives in Kiln.Logic, not Kiln.Host, so engine systems can read it as well as game systems.
/// Device capture (sampling the window's devices into a frame) stays in the host.
/// </para>
/// <para>
/// Scaffold. Fixed: one accessor, live only inside a step. TODO(§9): <c>Mouse</c>,
/// <c>Keyboard</c>, <c>Gamepads</c>, <c>Text</c>, <c>Raw</c> and <c>Binds</c> land on the same
/// context in Kiln track step 4 (KR-21).
/// </para>
/// </remarks>
public static class Input
{
    /// <summary>This step's intents, in the order they were posted.</summary>
    public static IReadOnlyList<Intent> Intents => Current()?.Intents ?? [];

    static StepInput? Current()
    {
        var current = StepContext.Current;
#if DEBUG
        if (current is null)
            throw new InvalidOperationException("Input is only readable inside a simulation step (§9).");
#endif
        return current;
    }
}
