using Kiln.Core.Time;
using Kiln.Logic.Entities;
using Kiln.Logic.InputModule;

namespace Kiln.Logic.Simulation;

/// <summary>
/// The world plus its systems, stepped one fixed tick at a time (§1, §10, KR-01, KR-02, KR-28).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Step"/> runs every registered system, phase by phase in <see cref="SystemPhase"/>
/// order, then registration order within a phase. Every system runs on every step.
/// The step's input is readable through <see cref="Input"/> for the
/// duration of the call (D070).
/// </para>
/// <para>
/// Single-threaded: it steps on the calling thread and never starts a thread or takes a lock.
/// When and on which thread to step is the host's decision; a headless run and the windowed
/// run call the same method.
/// </para>
/// </remarks>
public sealed class Simulation
{
    readonly ISystem[][] _phases;

    /// <summary>
    /// Builds a simulation over <paramref name="world"/> and freezes <paramref name="systems"/>.
    /// </summary>
    public Simulation(World world, SystemRegistry systems)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(systems);

        World = world;
        systems.Freeze();
        _phases =
        [
            [.. systems.In(SystemPhase.Ui)],
            [.. systems.In(SystemPhase.Services)],
            [.. systems.In(SystemPhase.Simulation)],
        ];
    }

    public World World { get; }

    /// <summary>The last completed step; 0 before the first.</summary>
    public long Tick { get; private set; }

    /// <summary>
    /// Runs one step with <paramref name="input"/> as its step input.
    /// </summary>
    /// <exception cref="SystemStepException">
    /// A system threw. The step is abandoned, and the exception names the system, its phase and
    /// the tick.
    /// </exception>
    public void Step(StepInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        Tick++;
        var time = new StepTime(Tick, FixedStep.DeltaSeconds);

        ISystem? current = null;
        var phase = SystemPhase.Ui;

        StepContext.Open(input);
        try
        {
            for (int p = 0; p < _phases.Length; p++)
            {
                phase = (SystemPhase)p;
                foreach (var system in _phases[p])
                {
                    current = system;
                    system.Step(World, in time);
                }
            }
        }
        catch (Exception ex) when (current is not null && ex is not SystemStepException)
        {
            throw new SystemStepException(current.GetType(), phase, Tick, ex);
        }
        finally
        {
            StepContext.Close();
        }
    }
}
