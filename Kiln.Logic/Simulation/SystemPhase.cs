namespace Kiln.Logic.Simulation;

/// <summary>
/// The phases systems register into. Every step runs them in this order, and registration
/// order applies within a phase (§9, D039, KR-28).
/// </summary>
/// <remarks>
/// The engine guarantees the phase order, so a game cannot put a world system ahead of its UI
/// by registration accident. Input flows main-thread consumers, then <see cref="Ui"/>, then
/// <see cref="Services"/>, then <see cref="Simulation"/>.
/// </remarks>
public enum SystemPhase
{
    /// <summary>UI hit-testing and focus; anything that must see input before the world does.</summary>
    Ui = 0,

    /// <summary>Driver systems of services (§10, KR-27).</summary>
    Services = 1,

    /// <summary>Entity systems: player controller, routing, animation, and so on.</summary>
    Simulation = 2,
}
