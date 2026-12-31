namespace Kiln.Logic.Simulation;

/// <summary>
/// Where a game registers its systems, during <c>IGame.ConfigureSystems</c> (§12, KR-02, KR-28).
/// </summary>
/// <remarks>
/// Order within a phase is call order. The set is fixed once <c>ConfigureSystems</c> returns:
/// adding a system after that throws.
/// </remarks>
public interface ISystemRegistry
{
    void Add(SystemPhase phase, ISystem system);
}
