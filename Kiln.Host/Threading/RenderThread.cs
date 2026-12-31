using Kiln.Host.Diagnostics;
using Kiln.Host.Hosting;
using Kiln.Render;

namespace Kiln.Host.Threading;

/// <summary>
/// The render thread: owns the <see cref="RenderManager"/> from initialisation to disposal and
/// renders a frame per iteration (§2, KR-04).
/// </summary>
/// <remarks>
/// It never waits for a simulation step. While the window is minimised it skips frames instead of
/// presenting to an invisible surface. The manager is disposed on this thread, so the
/// backend releases API objects while its context is current. A failure is recorded and requests
/// shutdown; the thread then ends.
/// </remarks>
internal sealed class RenderThread
{
    readonly RenderManager _manager;
    readonly Mailbox<PresentationState> _presentation;
    readonly HostFailure _failure;
    readonly Thread _thread;
    volatile bool _stop;

    public RenderThread(RenderManager manager, Mailbox<PresentationState> presentation, HostFailure failure)
    {
        _manager = manager;
        _presentation = presentation;
        _failure = failure;
        _thread = new Thread(Run) { Name = "Kiln Render", IsBackground = false };
    }

    public void Start() => _thread.Start();

    /// <summary>Asks the thread to finish its current frame, dispose the manager and end; waits for it.</summary>
    public void Stop()
    {
        _stop = true;
        if (_thread.IsAlive)
            _thread.Join();
    }

    void Run()
    {
        try
        {
            _manager.Initialise();
            while (!_stop)
            {
                if (_presentation.Read().Minimized)
                {
                    Thread.Sleep(16);
                    continue;
                }

                _manager.RenderFrame();
            }
        }
        catch (Exception ex)
        {
            _failure.Record("render thread", ex);
        }
        finally
        {
            try
            {
                _manager.Dispose();
            }
            catch (Exception ex)
            {
                _failure.Record("render thread", ex);
            }
        }
    }
}
