using System.Runtime.CompilerServices;
using Kiln.Host.Composition;
using Kiln.Host.Diagnostics;
using Kiln.Host.Threading;

namespace Kiln.Host.Hosting;

/// <summary>
/// Runs a game: composes it, then drives it windowed or headless (§12, D013, D067, KR-03).
/// </summary>
/// <remarks>
/// <para>
/// A game's entry point is one line, <c>return KilnHost.Run(new MyGame(), args);</c>. The instance
/// API exists for callers that want <see cref="Control"/> before the run starts. A host instance
/// runs once.
/// </para>
/// <para>
/// Every path composes through the same <see cref="GameComposer"/>, and composition failure is
/// handled here, once. The composer decides "device or none"; the host only routes on that.
/// </para>
/// <para>
/// Every path runs the same lifecycle, <see cref="HostRun"/>; a windowed run only adds a
/// presentation. Headless isolation: this class names no windowing type, and only
/// <see cref="CreateWindowPresentation"/> names the window presentation, so a headless run never
/// loads a windowing library.
/// </para>
/// </remarks>
public sealed class KilnHost
{
    readonly IGame _game;
    readonly HostOptions _options;
	int _started;

    public KilnHost(IGame game, HostOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(game);
        _game = game;
        _options = options ?? new HostOptions();

        if (_options.TimeScale is { } scale)
            Control.SetTimeScale(scale);
    }

    /// <summary>App-level control of the run: debug time scale, suspend, shutdown (§1).</summary>
    public HostControl Control { get; } = new();

    /// <summary>
    /// Composes and runs the game in a window, or without a device if its manifest says so.
    /// Blocks until the run ends.
    /// </summary>
    /// <returns>The process exit code: 0 for a clean shutdown, 1 for a failure.</returns>
    /// <exception cref="InvalidOperationException">This host has already run.</exception>
    public int Start()
    {
        EnsureFirstRun();
        var failure = new HostFailure(Control);
        try
        {
            if (!TryCompose(headless: false, failure, out var composed))
                return Report(failure);

            // No candidates: the composer decided "no device" (WantsDevice = false). The run is
            // then paced on the calling thread, with no window (D013).
            IPresentation? presentation = composed.BackendCandidates.Count > 0
                ? CreateWindowPresentation(composed, failure)
                : null;

			// FRANCODML @ 2026-10-12: Why KilnHost.Run -> KilnHost.Start -> HostRun.Run?
			new HostRun().Run(composed, presentation, paced: true, maxSteps: null, Control, failure);
            return Report(failure);
        }
        catch (Exception ex)
        {
            failure.Record("host", ex);
            return Report(failure);
        }
    }

    /// <summary>
    /// Composes and runs the game on the calling thread, with no window, device or render thread
    /// (D069). Unpaced by default. Blocks until the run ends.
    /// </summary>
    /// <returns>The process exit code: 0 for a clean shutdown, 1 for a failure.</returns>
    /// <exception cref="InvalidOperationException">This host has already run.</exception>
    public int StartHeadless(HeadlessOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        EnsureFirstRun();
        var failure = new HostFailure(Control);
        try
        {
            if (!TryCompose(headless: true, failure, out var composed))
                return Report(failure);

            // Never names the window presentation, so no windowing assembly is loaded.
            new HostRun().Run(composed, presentation: null, options.Paced, options.MaxSteps, Control, failure);
            return Report(failure);
        }
        catch (Exception ex)
        {
            failure.Record("host", ex);
            return Report(failure);
        }
    }

    /// <summary>Runs <paramref name="game"/> headless; the in-process form for tools and tests.</summary>
    public static int RunHeadless(IGame game, HeadlessOptions? options = null) =>
        new KilnHost(game).StartHeadless(options ?? new HeadlessOptions());

    /// <summary>
    /// Parses <paramref name="args"/> as <see cref="HostOptions"/> and runs the game: headless with
    /// <c>--headless</c>, otherwise as <see cref="Start"/> does.
    /// </summary>
    /// <returns>The process exit code.</returns>
    public static int Run(IGame game, string[] args)
    {
        HostOptions options;
        try
        {
            options = HostOptions.Parse(args);
        }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine($"kiln: {ex.Message}");
            return 1;
        }

        var host = new KilnHost(game, options);
        return options.Headless
            ? host.StartHeadless(new HeadlessOptions(options.Steps, options.Paced))
            : host.Start();
    }

    // The only member that names the window presentation; never called on a headless run.
    [MethodImpl(MethodImplOptions.NoInlining)]
    static IPresentation CreateWindowPresentation(ComposedGame composed, HostFailure failure) =>
        new WindowPresentation(composed, failure);

    bool TryCompose(bool headless, HostFailure failure, out ComposedGame composed)
    {
        try
        {
            composed = new GameComposer().Compose(_game, Control, _options, headless);
            return true;
        }
        catch (CompositionException ex)
        {
            failure.Record(ex.Hook, ex.InnerException ?? ex);
            if (ex.Started)
            {
                try
                {
                    _game.OnShutdown();
                }
                catch (Exception shutdownEx)
                {
                    failure.Record(nameof(IGame.OnShutdown), shutdownEx);
                }
            }

            composed = null!;
            return false;
        }
    }

    void EnsureFirstRun()
    {
        if (Interlocked.Exchange(ref _started, 1) != 0)
            throw new InvalidOperationException("A KilnHost runs once; create a new one to run again.");
    }

    static int Report(HostFailure failure)
    {
        failure.Report(Console.Error);
        return failure.HasFailed ? 1 : 0;
    }
}
