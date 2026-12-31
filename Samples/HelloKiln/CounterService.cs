namespace HelloKiln;

/// <summary>
/// A long-lived service outside the entity model, standing in for something like a scripting host
/// (spec §0, §12; KR-27).
/// </summary>
/// <remarks>
/// The game owns it: it is created in <c>OnStart</c>, handed to the system that drives it, and
/// disposed in <c>OnShutdown</c>. The engine has no registry for services and never calls one
/// directly. Touched only by the logic thread while steps run, and by main after the logic thread
/// has been joined.
/// </remarks>
sealed class CounterService : IDisposable
{
    /// <summary>Times the driver has acted on the service; one per step.</summary>
    public long Count { get; private set; }

    /// <summary>Times <see cref="Dispose"/> ran. The sample checks it is exactly one.</summary>
    public int DisposeCount { get; private set; }

    public void Increment() => Count++;

    public void Dispose() => DisposeCount++;
}
