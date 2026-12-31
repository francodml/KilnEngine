using Kiln.Core.Time;

namespace Kiln.Host.Hosting;

/// <summary>
/// What a game declares about how it wants to be run (§12, KR-03). The host reads it and acts
/// on it; the game never creates a window, picks a backend or writes a loop.
/// </summary>
/// <remarks>
/// It is data, and it names no windowing or graphics type (D072): a game can describe its window
/// without being able to reach one.
/// </remarks>
public sealed record GameManifest(string Name, string WindowTitle, WindowSize InitialSize)
{
    public bool VSync { get; init; } = true;

    /// <summary>
    /// Whether the game wants a window and a graphics device at all. When false, even a windowed
    /// start runs the game paced on the calling thread with no device.
    /// </summary>
    public bool WantsDevice { get; init; } = true;

    /// <summary>
    /// The most steps one simulation wake-up runs after a stall; real time owed beyond it is
    /// dropped (D035). Null for <see cref="FixedStep.DefaultCatchUpCap"/>; otherwise at least 1.
    /// </summary>
    public int? CatchUpCap { get; init; }

    /// <summary>
    /// The graphics backends the game wants, in order of preference, each optionally at a specific
    /// API version (D014, D073). A command-line override is tried first. Backends the
    /// host ships but the game does not list are tried last, at their default versions. Empty
    /// leaves the choice to the host.
    /// </summary>
    public IReadOnlyList<RenderBackendRequest> RenderBackends { get; init; } = [];

    internal int EffectiveCatchUpCap => CatchUpCap ?? FixedStep.DefaultCatchUpCap;

    /// <exception cref="ArgumentException">The manifest breaks one of its rules.</exception>
    internal void Validate()
    {
        if (CatchUpCap is < 1)
            throw new ArgumentException($"CatchUpCap is null for the default, and otherwise at least 1; got {CatchUpCap}.");
        if (InitialSize.Width < 1 || InitialSize.Height < 1)
            throw new ArgumentException($"InitialSize has width and height of at least 1; got {InitialSize.Width}x{InitialSize.Height}.");
        foreach (var request in RenderBackends)
            if (string.IsNullOrWhiteSpace(request.Name) || request.Major < 0 || request.Minor < 0)
                throw new ArgumentException($"A render backend request has a name and a non-negative version; got '{request}'.");
    }
}

/// <summary>A window size in pixels.</summary>
public readonly record struct WindowSize(int Width, int Height);
