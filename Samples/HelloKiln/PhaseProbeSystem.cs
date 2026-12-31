using Kiln.Core.Time;
using Kiln.Logic.Entities;
using Kiln.Logic.Simulation;

namespace HelloKiln;

/// <summary>Records that it ran, and with which delta, so the run can check phase order.</summary>
sealed class PhaseProbeSystem(string name, RunLog log) : ISystem
{
    public void Step(World world, in StepTime time) => log.Record(time.Tick, name, time.DeltaSeconds);
}
