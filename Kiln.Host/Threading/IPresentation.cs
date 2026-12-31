namespace Kiln.Host.Threading;

/// <summary>
/// The optional part of a run that shows the game: a window, a graphics backend, a render thread
/// (§2, §12, D013).
/// </summary>
/// <remarks>
/// <para>
/// A run is one lifecycle, <see cref="HostRun"/>, with or without a presentation. A headless run
/// and a device-less run simply have none. This keeps windowed and headless runs from each
/// carrying their own copy of the lifecycle, which is the run-level twin of having two composers.
/// </para>
/// <para>
/// This interface names no windowing type, so <see cref="HostRun"/> can depend on it while a
/// headless run still never loads a windowing library. All members are called on the
/// main thread.
/// </para>
/// </remarks>
internal interface IPresentation
{
    /// <summary>
    /// Creates the window and the backend and starts rendering. Returns false, with the failure
    /// recorded, if no backend could be brought up.
    /// </summary>
    /// <param name="channels">The run's channels. The presentation keeps only the ends it writes.</param>
    bool Open(ChannelManager channels);

    /// <summary>
    /// Pumps window events once, then posts what they produced as one input batch. Returns false
    /// once the user has closed the window.
    /// </summary>
    bool Pump();

    /// <summary>Stops rendering and drops the window. Safe to call after a failed <see cref="Open"/>.</summary>
    void Close();
}
