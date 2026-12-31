using Kiln.Host.Diagnostics;
using Kiln.Host.Hosting;

namespace Kiln.Host.Threading;

/// <summary>
/// The logic (simulation) thread: owns the world and steps it, while the main thread pumps the
/// window and the render thread draws (§2, KR-04).
/// </summary>
/// <remarks>
/// <see cref="HostRun"/> starts it when the run has a presentation and joins it before
/// <c>OnShutdown</c>; a run without a presentation steps on the calling thread instead. A failure
/// is recorded and requests shutdown, so the main loop ends too.
/// </remarks>
internal sealed class LogicThread
{
    readonly Thread _thread;

    public LogicThread(SimulationDriver driver, HostFailure failure)
    {
        _thread = new Thread(() =>
        {
            try
            {
                driver.RunPaced(null);
            }
            catch (Exception ex)
            {
                failure.Record("logic thread", ex);
            }
        })
        {
            Name = "Kiln Logic",
            IsBackground = false,
        };
    }

    public void Start() => _thread.Start();

    /// <summary>Waits for the thread to end. Shutdown must already have been requested.</summary>
    public void Join()
    {
        if (_thread.ThreadState != ThreadState.Unstarted)
            _thread.Join();
    }
}
