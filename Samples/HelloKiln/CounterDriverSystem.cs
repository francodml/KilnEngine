using Kiln.Core.Time;
using Kiln.Logic.Entities;
using Kiln.Logic.Simulation;

namespace HelloKiln;

/// <summary>
/// Drives the <see cref="CounterService"/> once per step from the <c>Services</c> phase, whether or
/// not the world holds anything (KR-27).
/// </summary>
sealed class CounterDriverSystem(CounterService service) : ISystem
{
    public void Step(World world, in StepTime time) => service.Increment();
}
