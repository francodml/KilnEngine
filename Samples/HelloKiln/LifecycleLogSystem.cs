using Kiln.Core.Time;
using Kiln.Logic.Entities;
using Kiln.Logic.InputModule;
using Kiln.Logic.Simulation;

namespace HelloKiln;

/// <summary>
/// Prints each window lifecycle intent on the step that received it (KR-25).
/// </summary>
/// <remarks>
/// It only observes: the sample keeps simulating whatever the window does. A game that wants to
/// stop its own clock on minimise would do it here, never through host control.
/// </remarks>
sealed class LifecycleLogSystem : ISystem
{
    public void Step(World world, in StepTime time)
    {
        foreach (var intent in Input.Intents)
        {
            if (intent is WindowLifecycleIntent lifecycle)
                Console.WriteLine($"tick {time.Tick}: {lifecycle.Change}");
        }
    }
}
