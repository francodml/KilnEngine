using Kiln.Host.Hosting;
using Kiln.Logic.Entities;
using Kiln.Logic.Simulation;
using Kiln.Resources;

namespace Kiln.Host.Composition;

/// <summary>
/// Builds a game into a runnable simulation: the one composer every run goes through
/// (§12, D013, D068, KR-03).
/// </summary>
/// <remarks>
/// <para>
/// It owns construction order and implementation choice. The order is D068's: configure
/// resources, configure the world, start, configure systems. The choice is "device or none"
/// and, when there is a device, which backends to try, by name and requested version.
/// </para>
/// <para>
/// Windowed, device-less and headless runs all use this composer; they differ only in what they
/// build around its result. A second composer would be the parallel wiring path that §12
/// forbids. It names no windowing or graphics type, so a headless run never loads
/// one, and it runs before any window exists, so a failing <c>OnStart</c> opens no
/// window.
/// </para>
/// </remarks>
internal sealed class GameComposer
{
    /// <param name="control">Passed only so that <see cref="GameContext.RequestShutdown"/> can forward to it.</param>
    /// <param name="headless">A headless run never gets a device, whatever the manifest says.</param>
    /// <exception cref="CompositionException">A hook threw, or the manifest is invalid.</exception>
    public ComposedGame Compose(IGame game, HostControl control, HostOptions options, bool headless)
    {
        ArgumentNullException.ThrowIfNull(game);

        bool started = false;
        string hook = "Manifest";
        try
        {
            var manifest = game.Manifest;
            manifest.Validate();

            IReadOnlyList<RenderBackendRequest> candidates = headless || !manifest.WantsDevice
                ? []
                : BackendSelection.Order(options.RenderBackend, manifest.RenderBackends, Console.Error);

            var world = new World();

            hook = nameof(IGame.ConfigureResources);
            game.ConfigureResources(new ResourceRegistry());

            hook = nameof(IGame.ConfigureWorld);
            game.ConfigureWorld(world);

            var context = new GameContext(world, control);
            hook = nameof(IGame.OnStart);
            game.OnStart(context);
            started = true;

            var systems = new SystemRegistry();
            hook = nameof(IGame.ConfigureSystems);
            game.ConfigureSystems(systems);

            return new ComposedGame(game, new Simulation(world, systems), context, manifest, candidates);
        }
        catch (Exception ex)
        {
            throw new CompositionException(hook, started, ex);
        }
    }
}

/// <summary>A composed game, ready to run.</summary>
/// <param name="BackendCandidates">Backends to try, in order, each at a requested version (D073). Empty means no device: no window, backend or render thread.</param>
internal sealed record ComposedGame(
    IGame Game,
    Simulation Simulation,
    GameContext Context,
    GameManifest Manifest,
    IReadOnlyList<RenderBackendRequest> BackendCandidates);

/// <summary>
/// Composition failed in <see cref="Hook"/>. <see cref="Started"/> says whether <c>OnStart</c>
/// returned, in which case the caller still runs <c>OnShutdown</c> so the game can dispose its
/// services.
/// </summary>
internal sealed class CompositionException(string hook, bool started, Exception inner)
    : Exception($"{hook} failed", inner)
{
    public string Hook { get; } = hook;

    public bool Started { get; } = started;
}
