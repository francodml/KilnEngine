using Kiln.Host.Threading;

namespace Kiln.Host.Hosting;

/// <summary>
/// The host-control block: how the application tells the loop to run (§1, §2, KR-04).
/// </summary>
/// <remarks>
/// <para>
/// App-level only: debug slow motion, a suspend for a debugger break, and shutdown. It is never
/// how a game pauses or changes speed. Those are game state inside game systems, and suspending
/// here stops every system, which is exactly why a game's pause must not use it.
/// </para>
/// <para>
/// It is not part of the step input or the replay record. The simulation driver reads it at a
/// step boundary. Any thread may call it: each call publishes a new immutable state.
/// </para>
/// </remarks>
public sealed class HostControl
{
    readonly Mailbox<HostControlState> _state = new(HostControlState.Initial);

    /// <summary>Scales simulated time against real time, for debugging. 1 is normal speed.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="scale"/> is not greater than zero.</exception>
    public void SetTimeScale(double scale)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(scale);
        _state.Update(s => s with { TimeScale = scale });
    }

    /// <summary>Stops stepping until <see cref="Resume"/>. Owed time is discarded, not replayed.</summary>
    public void Suspend() => _state.Update(s => s with { Suspended = true });

    public void Resume() => _state.Update(s => s with { Suspended = false });

    /// <summary>Ends the run after the current step.</summary>
    public void RequestShutdown() => _state.Update(s => s with { ShutdownRequested = true });

    internal HostControlState Current => _state.Read();
}

/// <summary>One immutable snapshot of <see cref="HostControl"/>.</summary>
internal sealed record HostControlState(double TimeScale, bool Suspended, bool ShutdownRequested)
{
    public static HostControlState Initial { get; } = new(1.0, false, false);
}
