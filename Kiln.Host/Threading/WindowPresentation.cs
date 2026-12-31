using System.Numerics;
using System.Threading.Channels;
using Kiln.Host.Composition;
using Kiln.Host.Diagnostics;
using Kiln.Host.Hosting;
using Kiln.Host.Input;
using Kiln.Host.Rendering;
using Kiln.Logic.InputModule;
using Kiln.Render;
using Silk.NET.Maths;
using Silk.NET.Windowing;

namespace Kiln.Host.Threading;

/// <summary>
/// Shows a composed game in a window: the window, the graphics backend, the render thread, and the
/// main thread's event pump (§2, §8, §12, KR-04).
/// </summary>
/// <remarks>
/// <para>
/// The only type, with <see cref="ShippedBackends"/>, that uses windowing. A headless run never
/// creates one, so it never loads a windowing library. The game is already composed
/// when this opens, so no window exists until <c>OnStart</c> has returned.
/// </para>
/// <para>
/// The main thread owns the window: it creates it, pumps its events by hand rather than through
/// <c>IWindow.Run</c>, and publishes what the render thread needs through a mailbox. The GL
/// context is released from the main thread before the render thread takes it. Every member runs
/// on the main thread.
/// </para>
/// <para>
/// Focus and minimise changes become <see cref="WindowLifecycleIntent"/>s (KR-25, D034). The host
/// keeps ticking through them; pausing is the game's decision. They are collected during a pump
/// and posted as one batch at its end, so a change is delivered once, in order.
/// </para>
/// </remarks>
internal sealed class WindowPresentation : IPresentation
{
    // A dark slate, so a cleared window is visibly not a blank one.
    static readonly Vector4 ClearColour = new(0.10f, 0.12f, 0.16f, 1f);

    readonly ComposedGame _composed;
    readonly HostFailure _failure;
    readonly List<Intent> _pending = [];
    ChannelWriter<InputBatch>? _input;
    WindowState _lastState;
    IWindow? _window;
    RenderThread? _renderThread;

    public WindowPresentation(ComposedGame composed, HostFailure failure)
    {
        _composed = composed;
        _failure = failure;
    }

    public bool Open(ChannelManager channels)
    {
        ShippedBackends.AssertMatches(BackendSelection.Shipped);

        if (!TryCreateWindow(out var window, out var backend))
            return false;
        _window = window;
        _input = channels.InputWriter;

        _lastState = window.WindowState;
        window.FocusChanged += focused =>
            _pending.Add(new WindowLifecycleIntent(focused ? WindowLifecycleChange.FocusGained : WindowLifecycleChange.FocusLost));
        window.StateChanged += OnStateChanged;

        // The context is current on main after Initialize; the render thread takes it.
        window.GLContext?.Clear();

        var presentation = new Mailbox<PresentationState>(Presentation(window));
        window.FramebufferResize += _ => presentation.Publish(Presentation(window));
        window.StateChanged += _ => presentation.Publish(Presentation(window));

        var manager = new RenderManager(backend.Create(window, _composed.Manifest.VSync), ClearColour);
        _renderThread = new RenderThread(manager, presentation, _failure);
        _renderThread.Start();
        return true;
    }

    public bool Pump()
    {
        var window = _window!;
        if (window.IsClosing)
            return false;

        window.DoEvents();

        if (_pending.Count > 0)
        {
            _input!.TryWrite(new InputBatch([.. _pending]));
            _pending.Clear();
        }

        Thread.Sleep(1);
        return !window.IsClosing;
    }

    // One intent per edge into or out of the minimised state. Moves between normal and
    // maximised are not lifecycle changes.
    void OnStateChanged(WindowState state)
    {
        bool wasMinimized = _lastState == WindowState.Minimized;
        bool isMinimized = state == WindowState.Minimized;
        _lastState = state;

        if (isMinimized != wasMinimized)
            _pending.Add(new WindowLifecycleIntent(isMinimized ? WindowLifecycleChange.Minimized : WindowLifecycleChange.Restored));
    }

    public void Close()
    {
        _renderThread?.Stop();
        _renderThread = null;

        if (_window is { } window)
        {
            window.Reset();
            window.Dispose();
            _window = null;
        }
    }

    bool TryCreateWindow(out IWindow window, out ShippedBackend backend)
    {
        var manifest = _composed.Manifest;
        Exception? last = null;

        foreach (var request in _composed.BackendCandidates)
        {
            var (candidate, major, minor) = ShippedBackends.Resolve(request, Console.Error);
            IWindow? created = null;
            try
            {
                created = Window.Create(WindowOptions.Default with
                {
                    Title = manifest.WindowTitle,
                    Size = new Vector2D<int>(manifest.InitialSize.Width, manifest.InitialSize.Height),
                    API = candidate.WindowApi(major, minor),
                    VSync = false, // the backend sets the swap interval on the render thread
                    ShouldSwapAutomatically = false,
                    IsEventDriven = false,
                });
                created.Initialize();

                Console.Error.WriteLine($"kiln: render backend: {candidate.Name} {major}.{minor}");
                window = created;
                backend = candidate;
                return true;
            }
            catch (Exception ex)
            {
                last = ex;
                Console.Error.WriteLine($"kiln: render backend '{candidate.Name}' {major}.{minor} could not create a window: {ex.Message}");
                created?.Dispose();
            }
        }

        _failure.Record("window creation", last ?? new InvalidOperationException("No render backend is available."));
        window = null!;
        backend = null!;
        return false;
    }

    static PresentationState Presentation(IWindow window) =>
        new(window.FramebufferSize.X, window.FramebufferSize.Y, window.WindowState == WindowState.Minimized);
}
