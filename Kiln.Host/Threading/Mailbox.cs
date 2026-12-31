namespace Kiln.Host.Threading;

/// <summary>
/// A latest-value slot between threads: the writer publishes a new immutable value and the
/// reader takes whatever is current at its own boundary (§2, KR-04).
/// </summary>
/// <remarks>
/// Latest value wins, so this is for state, not for streams (a stream that must not lose items
/// goes through a channel). <typeparamref name="T"/> must be immutable: a reference swap of an
/// immutable record is a publication, not shared mutable state, and needs no lock.
/// </remarks>
internal sealed class Mailbox<T> where T : class
{
    T _value;

    public Mailbox(T initial) => _value = initial;

    public T Read() => Volatile.Read(ref _value);

    public void Publish(T value) => Volatile.Write(ref _value, value);

    /// <summary>
    /// Replaces the value with <paramref name="update"/> applied to the current one, retrying if
    /// another writer got there first, so concurrent updates are never lost.
    /// </summary>
    public void Update(Func<T, T> update)
    {
        T seen, next;
        do
        {
            seen = Volatile.Read(ref _value);
            next = update(seen);
        }
        while (!ReferenceEquals(Interlocked.CompareExchange(ref _value, next, seen), seen));
    }
}
