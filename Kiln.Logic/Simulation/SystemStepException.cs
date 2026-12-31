namespace Kiln.Logic.Simulation;

/// <summary>
/// A system threw during a step. Carries which system, in which phase, at which tick, so the
/// host can report the failure precisely (§11, §12, KR-02).
/// </summary>
/// <remarks>
/// The step that threw is abandoned, never continued; the host stops the run.
/// </remarks>
public sealed class SystemStepException : Exception
{
    public SystemStepException(Type systemType, SystemPhase phase, long tick, Exception inner)
        : base($"{systemType.Name} threw in phase {phase} at tick {tick}", inner)
    {
        SystemType = systemType;
        Phase = phase;
        Tick = tick;
    }

    public Type SystemType { get; }

    public SystemPhase Phase { get; }

    public long Tick { get; }
}
