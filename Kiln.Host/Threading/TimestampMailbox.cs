namespace Kiln.Host.Threading;

/// <summary>
/// The monotonic timestamp the main thread publishes for the logic thread (§1, §2, KR-01).
/// </summary>
/// <remarks>
/// Main is the only writer, once per pass of its loop; the logic thread derives its accumulator
/// from it and reads no clock of its own. While main is blocked (a window drag on Windows holds it
/// in the OS's modal loop), the timestamp stands still and so does the tick; afterwards the
/// catch-up cap bounds the burst (D035). One <c>long</c>, read and written with <see cref="Volatile"/>.
/// </remarks>
internal sealed class TimestampMailbox
{
    long _timestamp;

    public void Publish(long timestamp) => Volatile.Write(ref _timestamp, timestamp);

    public long Read() => Volatile.Read(ref _timestamp);
}
