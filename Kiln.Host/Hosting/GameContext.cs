using Kiln.Logic.Entities;

namespace Kiln.Host.Hosting;

/// <summary>
/// What <see cref="IGame.OnStart"/> receives (§12, KR-03).
/// </summary>
/// <remarks>
/// It carries no clock: systems get time as <c>StepTime</c> on each step. Step input is read
/// through <c>Kiln.Logic.InputModule.Input</c>, not through the context (D070).
/// </remarks>
public sealed class GameContext
{
    readonly HostControl _control;

    internal GameContext(World world, HostControl control)
    {
        World = world;
        _control = control;
    }

    public World World { get; }

    /// <summary>
    /// Ends the run after the current step. Safe to call from a system during a step.
    /// </summary>
    public void RequestShutdown() => _control.RequestShutdown();
}
