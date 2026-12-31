using System.Diagnostics;
using System.Globalization;
using Kiln.Host.Hosting;
using Kiln.Logic.Simulation;

namespace HelloKiln;

/// <summary>
/// The sample game: a manifest, the hooks, and a few systems that prove the engine's contract.
/// It never touches a window, a device or a loop; <see cref="KilnHost"/> does.
/// </summary>
/// <remarks>
/// Run headless (<c>--headless</c>) or without a device (<c>--no-device</c>), it checks itself on
/// shutdown and fails the run if anything is off, so the exit code is the verdict. Sample-only
/// arguments:
/// <list type="bullet">
/// <item><c>--no-device</c> sets <see cref="GameManifest.WantsDevice"/> to false: the host then opens no
/// window and paces the steps on the calling thread;</item>
/// <item><c>--quit-at &lt;n&gt;</c> ends the run after tick n through <see cref="GameContext.RequestShutdown"/>;</item>
/// <item><c>--fail-in &lt;OnStart|ConfigureSystems&gt;</c> throws from that hook;</item>
/// <item><c>--fail-at &lt;n&gt;</c> registers a <see cref="FailingProbeSystem"/> that throws at tick n.</item>
/// </list>
/// The last two exercise the host's failure path.
/// </remarks>
sealed class HelloKilnGame : IGame
{
    readonly RunLog _log = new("ui", "services", "sim-a", "sim-b");
    readonly Stopwatch _wallClock = new();
    readonly bool _headless;
    readonly bool _noDevice;
    readonly long? _steps;
    readonly long? _quitAt;
    readonly string? _failIn;
    readonly long? _failAt;
    GameContext? _context;
    CounterService? _counter;
    LateAddProbeSystem? _lateAdd;

    public HelloKilnGame()
    {
        var args = Environment.GetCommandLineArgs();
        _headless = args.Contains("--headless");
        _noDevice = args.Contains("--no-device");
        _steps = Number(args, "--steps");
        _quitAt = Number(args, "--quit-at");
        _failAt = Number(args, "--fail-at");
        int failIn = Array.IndexOf(args, "--fail-in");
        _failIn = failIn >= 0 && failIn + 1 < args.Length ? args[failIn + 1] : null;

        Manifest = new("Hello Kiln", "Hello Kiln", new WindowSize(1280, 720))
        {
            VSync = true,
            WantsDevice = !_noDevice,
        };
    }

    public GameManifest Manifest { get; }

    public void OnStart(GameContext context)
    {
        FailIfAsked(nameof(OnStart));
        _context = context;
        // The game owns its services; OnStart runs before ConfigureSystems, so the driver can be
        // handed the instance there (D068, KR-27).
        _counter = new CounterService();
        // Main thread, before any step: measuring real time here does not touch the simulation.
        _wallClock.Start();
    }

    public void ConfigureSystems(ISystemRegistry systems)
    {
        FailIfAsked(nameof(ConfigureSystems));

        // Registered out of phase order on purpose: the engine runs Ui, then Services, then
        // Simulation, whatever the registration order across phases.
        systems.Add(SystemPhase.Simulation, new PhaseProbeSystem("sim-a", _log));
        systems.Add(SystemPhase.Services, new PhaseProbeSystem("services", _log));
        systems.Add(SystemPhase.Services, new CounterDriverSystem(_counter!));
        systems.Add(SystemPhase.Simulation, new PhaseProbeSystem("sim-b", _log));
        systems.Add(SystemPhase.Ui, new PhaseProbeSystem("ui", _log));
        systems.Add(SystemPhase.Ui, new LifecycleLogSystem());
        systems.Add(SystemPhase.Simulation, new ReportSystem(_log));

        // Kept past ConfigureSystems on purpose: the probe proves the registry is frozen.
        _lateAdd = new LateAddProbeSystem(systems, _log);
        systems.Add(SystemPhase.Simulation, _lateAdd);

        if (_quitAt is { } tick)
            systems.Add(SystemPhase.Simulation, new QuitAtSystem(_context!, tick));

        if (_failAt is { } failTick)
            systems.Add(SystemPhase.Simulation, new FailingProbeSystem(failTick));
    }

    public void OnShutdown()
    {
        // Main thread, after the simulation has stopped. The elapsed time includes startup; the
        // host's own diagnostics line measures from the first step.
        _log.Finish();
        // After the last step: the host joined the logic thread before calling OnShutdown.
        _counter?.Dispose();
        double seconds = _wallClock.Elapsed.TotalSeconds;
        bool silkLoaded = AppDomain.CurrentDomain.GetAssemblies()
            .Any(a => a.GetName().Name is { } n && (n.StartsWith("Silk.NET", StringComparison.Ordinal) || n.StartsWith("Kiln.Render", StringComparison.Ordinal)));

        Console.WriteLine($"steps: {_log.LastTick}, elapsed: {seconds:F2} s, rate: {(seconds > 0 ? _log.LastTick / seconds : 0):F2} steps/s");
        Console.WriteLine($"order: {Verdict(_log.OrderOk)}, delta: {Verdict(_log.DeltaOk)}, late registration rejected: {Verdict(_lateAdd?.Rejected == true)}");
        Console.WriteLine($"service: count {_counter?.Count}, disposed {_counter?.DisposeCount}x, matches steps: {Verdict(_counter?.Count == _log.LastTick)}");
        Console.WriteLine($"windowing or graphics assemblies loaded: {(silkLoaded ? "yes" : "no")}");
        Console.WriteLine("shutdown");

        // Neither run creates a window, so neither may load a windowing or graphics library.
        if (_headless || _noDevice)
            SelfCheck(silkLoaded);
    }

    void SelfCheck(bool silkLoaded)
    {
        var failures = new List<string>();
        if (!_log.OrderOk) failures.Add("phase order");
        if (!_log.DeltaOk) failures.Add("fixed delta");
        if (_lateAdd?.Rejected != true) failures.Add("late registration was not rejected");
        if (_counter?.Count != _log.LastTick) failures.Add($"service count {_counter?.Count} differs from steps {_log.LastTick}");
        if (_counter?.DisposeCount != 1) failures.Add($"service disposed {_counter?.DisposeCount ?? 0} times, expected once");
        if (silkLoaded) failures.Add("a windowing or graphics assembly was loaded");

        // An injected failure ends the run early by design; the host already reports it.
        long? expected = _failAt is null ? _quitAt ?? _steps : null;
        if (expected is { } n && _log.LastTick != n)
            failures.Add($"expected {n} steps, ran {_log.LastTick}");

        if (failures.Count > 0)
            throw new InvalidOperationException("self-check failed: " + string.Join("; ", failures));

        Console.WriteLine("self-check: OK");
    }

    void FailIfAsked(string hook)
    {
        if (string.Equals(_failIn, hook, StringComparison.Ordinal))
            throw new InvalidOperationException($"Injected failure in {hook} (--fail-in).");
    }

    static string Verdict(bool ok) => ok ? "OK" : "WRONG";

    static long? Number(string[] args, string name)
    {
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length && long.TryParse(args[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;
    }
}
