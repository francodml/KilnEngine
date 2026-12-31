using Kiln.Core.Time;

namespace HelloKiln;

/// <summary>
/// What the probe systems saw: the order they ran in on every step, the last tick, and whether
/// every step's delta was the fixed step.
/// </summary>
/// <remarks>
/// Written on the logic thread during steps; read on the main thread after the logic thread has
/// been joined, or by a system inside a step. No locking is needed for either.
/// </remarks>
sealed class RunLog
{
    readonly string[] _expected;
    readonly List<string> _current = [];
    long _currentTick;

    public RunLog(params string[] expectedOrder) => _expected = expectedOrder;

    /// <summary>False once any completed step ran its probes in a different order.</summary>
    public bool OrderOk { get; private set; } = true;

    /// <summary>False once any probe saw a delta other than the fixed step.</summary>
    public bool DeltaOk { get; private set; } = true;

    public long LastTick { get; private set; }

    public void Record(long tick, string name, float deltaSeconds)
    {
        if (tick != _currentTick)
        {
            Finish();
            _currentTick = tick;
        }

        _current.Add(name);
        LastTick = tick;
        if (deltaSeconds != FixedStep.DeltaSeconds)
            DeltaOk = false;
    }

    /// <summary>Checks the step in progress, so the result covers every step that ran.</summary>
    public void Finish()
    {
        if (_current.Count > 0 && !_current.SequenceEqual(_expected))
            OrderOk = false;
        _current.Clear();
    }
}
