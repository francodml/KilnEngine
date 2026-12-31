using Kiln.Host.Hosting;
using Kiln.Logic.Simulation;

namespace Kiln.Host.Diagnostics;

/// <summary>
/// The first failure of a run, from any thread, and the shutdown it triggers (§11, KR-03).
/// </summary>
/// <remarks>
/// Only the first failure is kept: later ones are usually consequences of it. Recording one
/// requests shutdown, so every thread winds down at its next boundary. Any thread may record;
/// <see cref="Report"/> runs on main after the other threads have been joined.
/// </remarks>
internal sealed class HostFailure
{
    sealed record Entry(string Source, Exception Exception);

    readonly HostControl _control;
    Entry? _first;

    public HostFailure(HostControl control) => _control = control;

    public bool HasFailed => Volatile.Read(ref _first) is not null;

    public void Record(string source, Exception exception)
    {
        Interlocked.CompareExchange(ref _first, new Entry(source, exception), null);
        _control.RequestShutdown();
    }

    /// <summary>Writes the failure, if any, naming its source; a system failure names the system, phase and tick.</summary>
    public void Report(TextWriter writer)
    {
        var first = Volatile.Read(ref _first);
        if (first is null)
            return;

        if (first.Exception is SystemStepException step)
            writer.WriteLine($"kiln: {first.Source} failed: system {step.SystemType.Name} threw in phase {step.Phase} at tick {step.Tick}");
        else
            writer.WriteLine($"kiln: {first.Source} failed");

        writer.WriteLine(first.Exception);
    }
}
