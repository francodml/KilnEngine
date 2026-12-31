namespace Kiln.Logic.InputModule;

/// <summary>
/// The ambient context of the step running on this thread (§9, KR-04, D070).
/// </summary>
/// <remarks>
/// <para>
/// <c>Simulation.Step</c> opens it around each step and closes it when the step ends, even if
/// the step throws. <see cref="Input"/> answers from it, so it is live only inside a step.
/// </para>
/// <para>
/// It is <c>[ThreadStatic]</c>: no lock, no thread, and two simulations
/// stepped on two threads (two headless tests, say) each see their own step.
/// </para>
/// </remarks>
public static class StepContext
{
    [ThreadStatic] static StepInput? _current;

    /// <summary>Whether a step is running on the calling thread.</summary>
    public static bool IsInStep => _current is not null;

    /// <summary>The current step's input, or <c>null</c> outside a step.</summary>
    internal static StepInput? Current => _current;

    /// <summary>Opens the context for one step. Steps do not nest.</summary>
    /// <exception cref="InvalidOperationException">A step is already open on this thread.</exception>
    internal static void Open(StepInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (_current is not null)
            throw new InvalidOperationException("A simulation step is already running on this thread; steps do not nest.");
        _current = input;
    }

    internal static void Close() => _current = null;
}
