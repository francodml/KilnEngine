using Kiln.Core.Time;
using Kiln.Logic.Entities;
using Kiln.Logic.Simulation;

namespace HelloKiln;

/// <summary>
/// On the first step, tries to register a system after <c>ConfigureSystems</c> has returned, and
/// records whether the engine refused.
/// </summary>
sealed class LateAddProbeSystem(ISystemRegistry registry, RunLog log) : ISystem
{
    /// <summary>Null until the first step; then whether the late registration was rejected.</summary>
    public bool? Rejected { get; private set; }

    public void Step(World world, in StepTime time)
    {
        if (time.Tick != 1)
            return;

        try
        {
            registry.Add(SystemPhase.Simulation, new PhaseProbeSystem("late", log));
            Rejected = false;
        }
        catch (InvalidOperationException)
        {
            Rejected = true;
        }
    }
}
