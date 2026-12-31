namespace Kiln.Host.Threading;

/// <summary>
/// A thread of the worker pool, which runs background jobs such as resource decoding (§2, §3,
/// KR-14).
/// </summary>
/// <remarks>
/// Placeholder: no body, and nothing constructs it yet. The pool lands in Kiln track step 2, with
/// §3 resource identity. Fixed now: the pool belongs to Kiln.Host, the only project that creates
/// threads. The libraries below it expose synchronous load and decode steps,
/// and the pool calls them.
/// </remarks>
internal sealed class TaskWorkerThread
{
}
