using Kiln.Core.Time;
using Kiln.Logic.Entities;

namespace Kiln.Logic.Simulation;

/// <summary>
/// A step participant: something that runs once on every engine tick (§10, §12, D012, KR-02).
/// </summary>
/// <remarks>
/// <para>
/// There is no setup hook: a system does its setup in its constructor. Systems are built in
/// <c>IGame.ConfigureSystems</c>, which runs after <c>IGame.OnStart</c> (D068), so a constructor
/// can already take the world, the services, and anything it wants to cache.
/// </para>
/// <para>
/// There is no ordering property. Order is the phase a system was registered into, then
/// registration order within it (<see cref="ISystemRegistry"/>), so step order reads in one
/// place rather than being scattered across system types.
/// </para>
/// <para>
/// Every registered system runs on every step. A game that pauses keeps its pause as game state
/// and lets each system decide what to do with it; the engine never skips a system.
/// Step input is read through <c>Kiln.Logic.InputModule.Input</c>, which is live during this call.
/// </para>
/// </remarks>
public interface ISystem
{
    void Step(World world, in StepTime time);
}
