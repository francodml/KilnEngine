namespace Kiln.Core.Time;

/// <summary>
/// The constants of the engine tick (§1, KR-01, D035).
/// </summary>
/// <remarks>
/// The fixed step is a constant of the build, not a setting: every system may rely on it, and
/// replays depend on it. Changing it is a one-line change here, never a runtime option.
/// </remarks>
public static class FixedStep
{
    /// <summary>Simulation steps per second of (unscaled) real time.</summary>
    public const int StepsPerSecond = 60;

    /// <summary>The simulated time one step covers. Every <see cref="StepTime"/> carries it.</summary>
    public const float DeltaSeconds = 1f / StepsPerSecond;

    /// <summary>
    /// The most steps one simulation wake-up runs when a game's manifest sets no cap of its
    /// own. Real time owed beyond the cap is dropped (D035).
    /// </summary>
    public const int DefaultCatchUpCap = 5;
}
