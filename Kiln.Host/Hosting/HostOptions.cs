using System.Globalization;

namespace Kiln.Host.Hosting;

/// <summary>
/// How the host was asked to run, usually parsed from the command line by
/// <see cref="KilnHost.Run"/> (§12, KR-03).
/// </summary>
/// <param name="RenderBackend">Tried before the manifest's backend requests (D014, D073).</param>
/// <param name="Headless">Run with no window, device or render thread.</param>
/// <param name="Steps">Headless step limit; null runs until shutdown is requested.</param>
/// <param name="Paced">Headless real-time pacing (D069).</param>
/// <param name="TimeScale">Debug slow motion through <see cref="HostControl"/>.</param>
public sealed record HostOptions(
    RenderBackendRequest? RenderBackend = null,
    bool Headless = false,
    long? Steps = null,
    bool Paced = false,
    double? TimeScale = null)
{
    /// <summary>
    /// Reads <c>--render-backend &lt;name&gt;[:&lt;major&gt;.&lt;minor&gt;]</c>, <c>--headless</c>, <c>--steps &lt;n&gt;</c>,
    /// <c>--paced</c> and <c>--time-scale &lt;x&gt;</c>. Every other argument is ignored: it belongs
    /// to the game.
    /// </summary>
    /// <exception cref="ArgumentException">A recognised argument has a missing or malformed value.</exception>
    public static HostOptions Parse(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        var options = new HostOptions();

        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--render-backend":
                    options = options with { RenderBackend = RenderBackendRequest.Parse(Value(args, ref i)) };
                    break;
                case "--headless":
                    options = options with { Headless = true };
                    break;
                case "--paced":
                    options = options with { Paced = true };
                    break;
                case "--steps":
                    var steps = Value(args, ref i);
                    if (!long.TryParse(steps, NumberStyles.None, CultureInfo.InvariantCulture, out var n) || n < 1)
                        throw new ArgumentException($"--steps expects a whole number of at least 1; got '{steps}'.");
                    options = options with { Steps = n };
                    break;
                case "--time-scale":
                    var scale = Value(args, ref i);
                    if (!double.TryParse(scale, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) || !(x > 0) || double.IsInfinity(x))
                        throw new ArgumentException($"--time-scale expects a number greater than 0; got '{scale}'.");
                    options = options with { TimeScale = x };
                    break;
            }
        }

        return options;
    }

    static string Value(string[] args, ref int i)
    {
        if (i + 1 >= args.Length)
            throw new ArgumentException($"{args[i]} expects a value.");
        return args[++i];
    }
}

/// <summary>How a headless run steps (D069).</summary>
/// <param name="MaxSteps">Stop after this many steps; null runs until shutdown is requested.</param>
/// <param name="Paced">Pace steps to real time instead of running them back to back.</param>
public sealed record HeadlessOptions(long? MaxSteps = null, bool Paced = false);
