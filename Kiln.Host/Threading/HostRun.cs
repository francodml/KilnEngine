using System.Diagnostics;
using System.Threading.Channels;
using Kiln.Host.Composition;
using Kiln.Host.Diagnostics;
using Kiln.Host.Hosting;
using Kiln.Host.Input;
using Kiln.Logic.InputModule;

namespace Kiln.Host.Threading;

/// <summary>
/// The one run lifecycle every composed game goes through, with or without a presentation
/// (§2, §12, D013, KR-03, KR-04).
/// </summary>
/// <remarks>
/// <para>
/// Steps, in order:
/// <list type="number">
/// <item>open the presentation, if there is one;</item>
/// <item>drive the game: with a presentation, the logic thread steps while main pumps the window,
/// publishes the §1 timestamp and posts input batches through the <see cref="ChannelManager"/>;
/// without one (headless, device-less), the simulation steps on the
/// calling thread, unpaced or paced (D069);</item>
/// <item>shut down: request shutdown, join the logic thread, <c>OnShutdown</c>,
/// close the presentation.</item>
/// </list>
/// Windowed, device-less and headless runs differ only in the presentation they pass, so the
/// shutdown order and the failure handling exist once.
/// </para>
/// <para>
/// Names no windowing type: a headless run uses this class too.
/// </para>
/// </remarks>
internal sealed class HostRun
{
    /// <param name="paced">Without a presentation: pace steps to real time (always true for a device-less windowed start).</param>
    /// <param name="maxSteps">Without a presentation: stop after this many steps; null runs until shutdown is requested.</param>
    /// <returns>0, or 1 if a failure was recorded. The caller reports it.</returns>
    public int Run(ComposedGame composed, IPresentation? presentation, bool paced, long? maxSteps, HostControl control, HostFailure failure)
    {
        LogicThread? logic = null;
        var clock = new Stopwatch();
        var channels = new ChannelManager();
        try
        {
            if (presentation is null)
            {
                // The calling thread is the composition root, so it is its own §1 "main": the
                // driver reads the clock directly. No window, device or render thread.
                var driver = new SimulationDriver(composed.Simulation, control, composed.Manifest.EffectiveCatchUpCap, Stopwatch.GetTimestamp);
                clock.Start();
                try
                {
                    if (paced)
                        driver.RunPaced(maxSteps);
                    else
                        driver.RunUnpaced(maxSteps);
                }
                catch (Exception ex)
                {
                    failure.Record("simulation", ex);
                }
            }
            else if (presentation.Open(channels))
            {
                // §1: main publishes the timestamp; the logic thread derives its steps from it.
                var timestamps = new TimestampMailbox();
                timestamps.Publish(Stopwatch.GetTimestamp());
                var input = channels.InputReader;
                var driver = new SimulationDriver(composed.Simulation, control, composed.Manifest.EffectiveCatchUpCap, timestamps.Read, () => TakeInput(input));

                logic = new LogicThread(driver, failure);
                clock.Start();
                logic.Start();

                while (!control.Current.ShutdownRequested && presentation.Pump())
                    timestamps.Publish(Stopwatch.GetTimestamp());
            }
        }
        catch (Exception ex)
        {
            failure.Record("host", ex);
        }
        finally
        {
            Shutdown(composed, presentation, logic, control, failure, clock);
        }

        return failure.HasFailed ? 1 : 0;
    }

    // Logic thread. Every batch waiting at a wake-up goes to its first step, in the order main
    // posted them; the driver gives later steps of the same wake-up no input, so an intent never
    // reaches two steps (§9 edge rule).
    static StepInput TakeInput(ChannelReader<InputBatch> input)
    {
        if (!input.TryRead(out var first))
            return StepInput.Empty;
        if (!input.TryRead(out var next))
            return new StepInput(InputFrame.Empty, first.Intents);

        var merged = new List<Intent>(first.Intents);
        do
            merged.AddRange(next.Intents);
        while (input.TryRead(out next));
        return new StepInput(InputFrame.Empty, [.. merged]);
    }

    static void Shutdown(ComposedGame composed, IPresentation? presentation, LogicThread? logic, HostControl control, HostFailure failure, Stopwatch clock)
    {
        // A window close reaches every thread the same way a shutdown request does.
        control.RequestShutdown();

        // The step in progress completes; the join publishes the logic thread's writes to main.
        logic?.Join();
        if (clock.IsRunning)
        {
            // Diagnostics (§11): the tick rate, measured by the host, which owns the clock (§1).
            double seconds = clock.Elapsed.TotalSeconds;
            long ticks = composed.Simulation.Tick;
            Console.Error.WriteLine($"kiln: {ticks} steps in {seconds:F2} s ({(seconds > 0 ? ticks / seconds : 0):F2} steps/s)");
        }

        try
        {
            composed.Game.OnShutdown();
        }
        catch (Exception ex)
        {
            failure.Record(nameof(IGame.OnShutdown), ex);
        }

        try
        {
            presentation?.Close();
        }
        catch (Exception ex)
        {
            failure.Record("presentation", ex);
        }
    }
}
