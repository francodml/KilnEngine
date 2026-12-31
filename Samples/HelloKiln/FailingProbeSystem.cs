using Kiln.Core.Time;
using Kiln.Logic.Entities;
using Kiln.Logic.Simulation;

namespace HelloKiln;

/// <summary>
/// Throws at a given tick, so the sample can show how the host reports a failing system: its
/// type, phase and tick, then an orderly shutdown and a non-zero exit.
/// </summary>
sealed class FailingProbeSystem(long tick) : ISystem
{
    public void Step(World world, in StepTime time)
    {
        if (time.Tick == tick)
            throw new InvalidOperationException($"Injected failure at tick {tick} (--fail-at).");
    }
}
