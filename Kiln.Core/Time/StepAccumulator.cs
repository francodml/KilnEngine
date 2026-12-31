namespace Kiln.Core.Time;

/// <summary>
/// Turns elapsed real time into a number of fixed steps to run (§1, KR-01).
/// </summary>
/// <remarks>
/// <para>
/// This is arithmetic, not scheduling: the caller measures real time (from whatever clock it
/// was given) and sleeps; the accumulator only says how many steps that time is worth. One
/// <see cref="Advance"/> call is one simulation wake-up, the unit the catch-up cap counts in.
/// </para>
/// <para>
/// Catch-up is capped (D035). After a stall the accumulator may hold many whole steps; at most
/// <c>cap</c> of them run, and the rest are dropped, keeping only the fractional remainder. A
/// long stall therefore costs wall-clock time rather than firing a burst of steps, and no step
/// is marked as part of a burst, so the steps a replay sees do not depend on frame timing.
/// </para>
/// <para>
/// The time scale is the host-control debug factor (slow motion), never a game speed:
/// a game's speed and pause are game state and never reach this type.
/// </para>
/// <para>Single-threaded: owned by whichever thread drives the simulation.</para>
/// </remarks>
public sealed class StepAccumulator
{
    const double StepSeconds = 1.0 / FixedStep.StepsPerSecond;

    double _accumulated;

    /// <summary>
    /// Adds <paramref name="elapsedSeconds"/> scaled by <paramref name="timeScale"/>, and returns
    /// how many steps to run now: the whole steps owed, at most <paramref name="cap"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="elapsedSeconds"/> is negative, <paramref name="timeScale"/> is not greater
    /// than zero, or <paramref name="cap"/> is less than one.
    /// </exception>
    public int Advance(double elapsedSeconds, double timeScale, int cap)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(elapsedSeconds);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(timeScale);
        ArgumentOutOfRangeException.ThrowIfLessThan(cap, 1);

        _accumulated += elapsedSeconds * timeScale;

        long owed = (long)Math.Floor(_accumulated / StepSeconds);
        _accumulated -= owed * StepSeconds;

        // Whole steps beyond the cap are dropped; only the fractional remainder carries over.
        return owed > cap ? cap : (int)owed;
    }

    /// <summary>
    /// Scaled time owed toward the next step, in seconds: always less than one step after
    /// <see cref="Advance"/>. A caller uses it to sleep until the next step is due.
    /// </summary>
    public double Owed => _accumulated;

    /// <summary>
    /// Discards all owed time. Used while the host is suspended, so that resuming does not
    /// replay the suspension as a burst.
    /// </summary>
    public void Reset() => _accumulated = 0;
}
