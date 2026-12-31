namespace Kiln.Core.Time;

/// <summary>
/// The engine tick as a system sees it: which step this is, and how much simulated time it
/// covers (§1, KR-01).
/// </summary>
/// <remarks>
/// <see cref="Tick"/> is 1 for the first step and increases by exactly one per step.
/// <see cref="DeltaSeconds"/> is always <see cref="FixedStep.DeltaSeconds"/>: the step is a
/// constant of the build, never a tunable, so a system may treat it as fixed.
///
/// This is the only clock the simulation sees. It never reads <see cref="RealTime"/>, and game
/// time (an in-universe clock, speed settings, pause) is game state that game systems advance
/// from these ticks, not something the engine knows about.
/// </remarks>
public readonly record struct StepTime(long Tick, float DeltaSeconds);

/// <summary>
/// Wall-clock time, for presentation: render interpolation, animation blending, UI transitions
/// (§1).
/// </summary>
/// <remarks>
/// The simulation never reads this. Rendering never reads <see cref="StepTime"/>.
/// TODO(§1): no consumer yet. Render interpolation (Kiln track step 2) is the first.
/// </remarks>
public readonly record struct RealTime(double Seconds, float DeltaSeconds);
