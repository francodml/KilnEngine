using Kiln.Core.Time;
using Kiln.Logic.Entities;
using Kiln.Logic.Simulation;

namespace HelloKiln;

/// <summary>
/// Prints the tick and the order check once per simulated second.
/// </summary>
/// <remarks>
/// It reads no real time: the simulation never does. Wall-clock rates are
/// measured outside the step, by the host's shutdown diagnostics and by the game's
/// <c>OnStart</c>/<c>OnShutdown</c> on the main thread.
/// </remarks>
sealed class ReportSystem(RunLog log) : ISystem
{
    public void Step(World world, in StepTime time)
    {
        if (time.Tick % FixedStep.StepsPerSecond == 0)
            Console.WriteLine($"tick {time.Tick}: order {(log.OrderOk ? "OK" : "WRONG")}");
    }
}
