namespace Kiln.Logic.Simulation;

/// <summary>
/// The engine's <see cref="ISystemRegistry"/>: one ordered list per phase (§12, KR-02, KR-28).
/// </summary>
/// <remarks>
/// Public and below the host on purpose (D013): a test or a tool can compose a
/// <see cref="Simulation"/> without referencing <c>Kiln.Host</c>. It freezes when a
/// <see cref="Simulation"/> is built from it; after that the system set never changes.
/// Single-threaded.
/// </remarks>
public sealed class SystemRegistry : ISystemRegistry
{
    readonly List<ISystem>[] _phases = [[], [], []];
    readonly HashSet<ISystem> _all = new(ReferenceEqualityComparer.Instance);

    /// <summary>Whether the system set is fixed.</summary>
    public bool Frozen { get; private set; }

    /// <exception cref="ArgumentNullException"><paramref name="system"/> is null.</exception>
    /// <exception cref="ArgumentException">The same instance is already registered, in any phase.</exception>
    /// <exception cref="InvalidOperationException">The registry is frozen.</exception>
    public void Add(SystemPhase phase, ISystem system)
    {
        ArgumentNullException.ThrowIfNull(system);
        if (Frozen)
            throw new InvalidOperationException("Systems can only be registered during IGame.ConfigureSystems.");
        if (!Enum.IsDefined(phase))
            throw new ArgumentOutOfRangeException(nameof(phase), phase, "Unknown system phase.");
        if (!_all.Add(system))
            throw new ArgumentException($"{system.GetType().Name} is already registered; an instance runs once per step.", nameof(system));

        _phases[(int)phase].Add(system);
    }

    internal void Freeze() => Frozen = true;

    internal IReadOnlyList<ISystem> In(SystemPhase phase) => _phases[(int)phase];
}
