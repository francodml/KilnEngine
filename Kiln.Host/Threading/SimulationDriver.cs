using System.Diagnostics;
using Kiln.Core.Time;
using Kiln.Host.Hosting;
using Kiln.Logic.InputModule;
using Kiln.Logic.Simulation;

namespace Kiln.Host.Threading;

/// <summary>
/// Decides when the simulation steps: the fixed-step loop (§1, KR-01, KR-04, D035, D069).
/// </summary>
/// <remarks>
/// <para>
/// The only place the accumulator meets a clock. The clock is injected (<c>now</c>, in
/// <see cref="Stopwatch"/> ticks): a windowed run passes the timestamp the main thread publishes
/// (§1), a run without a presentation passes <see cref="Stopwatch.GetTimestamp"/>, and a test or
/// a replay tool can pass a fake. The driver never reads a clock of its own.
/// </para>
/// <para>
/// It runs on whichever thread calls it: the logic thread in a windowed run, the calling thread
/// otherwise. Host control is read at each step boundary. The step in progress always completes;
/// shutdown takes effect between steps.
/// </para>
/// </remarks>
internal sealed class SimulationDriver
{
    const double StepSeconds = 1.0 / FixedStep.StepsPerSecond;

    readonly Simulation _simulation;
    readonly HostControl _control;
    readonly int _catchUpCap;
    readonly Func<long> _now;
    readonly Func<StepInput> _takeInputForFirstStep;

    /// <param name="takeInputForFirstStep">
    /// The input for the first step of a wake-up; later steps in the same wake-up get
    /// <see cref="StepInput.Empty"/>, so input posted once reaches exactly one step.
    /// </param>
    public SimulationDriver(Simulation simulation, HostControl control, int catchUpCap, Func<long> now, Func<StepInput>? takeInputForFirstStep = null)
    {
        _simulation = simulation;
        _control = control;
        _catchUpCap = catchUpCap;
        _now = now;
        _takeInputForFirstStep = takeInputForFirstStep ?? (static () => StepInput.Empty);
    }

    /// <summary>
    /// Steps at the fixed rate against the injected clock until shutdown is requested or
    /// <paramref name="maxSteps"/> steps have run.
    /// </summary>
    public void RunPaced(long? maxSteps)
    {
        var accumulator = new StepAccumulator();
        long last = _now();
        long ran = 0;

        while (true)
        {
            var state = _control.Current;
            if (state.ShutdownRequested)
                return;

            long now = _now();
            double elapsed = Math.Max(0, now - last) / (double)Stopwatch.Frequency;
            last = now;

            if (state.Suspended)
            {
                // Suspension is not replayed as a burst when it ends.
                accumulator.Reset();
                Thread.Sleep(10);
                continue;
            }

            int due = accumulator.Advance(elapsed, state.TimeScale, _catchUpCap);
            for (int i = 0; i < due; i++)
            {
                _simulation.Step(i == 0 ? _takeInputForFirstStep() : StepInput.Empty);
                ran++;
                if (ran == maxSteps || _control.Current.ShutdownRequested)
                    return;
            }

            // Sleep until the next step is due. A coarse OS timer only changes how many steps a
            // wake-up runs, never how many run per second.
            double untilNext = (StepSeconds - accumulator.Owed) / state.TimeScale;
            if (untilNext > 0.002)
                Thread.Sleep(1);
            else
                Thread.Yield();
        }
    }

    /// <summary>
    /// Steps back to back, unpaced, until shutdown is requested or <paramref name="maxSteps"/>
    /// steps have run (D069).
    /// </summary>
    public void RunUnpaced(long? maxSteps)
    {
        long ran = 0;
        while (ran != maxSteps && !_control.Current.ShutdownRequested)
        {
            _simulation.Step(_takeInputForFirstStep());
            ran++;
        }
    }
}
