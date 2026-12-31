using Kiln.Core.Time;
using Kiln.Host.Hosting;
using Kiln.Logic.Entities;
using Kiln.Logic.Simulation;

namespace HelloKiln;

/// <summary>
/// Ends the run after a given tick, through the game context: a system asking the host to stop.
/// </summary>
sealed class QuitAtSystem(GameContext context, long tick) : ISystem
{
    public void Step(World world, in StepTime time)
    {
        if (time.Tick == tick)
            context.RequestShutdown();
    }
}
