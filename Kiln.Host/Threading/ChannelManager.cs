using System.Threading.Channels;
using Kiln.Host.Input;

namespace Kiln.Host.Threading;

/// <summary>
/// Owns every channel between the host's threads, so the host classes do not each grow their own
/// (§2, KR-04).
/// </summary>
/// <remarks>
/// <para>
/// A channel carries a stream whose items must all arrive. <see cref="HostRun"/> creates it and
/// hands each thread only its own end: the presentation gets <see cref="InputWriter"/> on main, the
/// simulation driver drains <see cref="InputReader"/> on the logic thread. Each channel has exactly
/// one writer thread and one reader thread, and is created to say so.
/// </para>
/// <para>
/// Latest-value state (host control, the published timestamp, presentation state) is not a
/// stream and goes through a <see cref="Mailbox{T}"/> instead.
/// </para>
/// <para>
/// Fixed: input batches from main to logic. TODO(§2): the delta channel (logic to render) and the
/// feedback channel (render to logic) land here in Kiln track step 2.
/// </para>
/// </remarks>
internal sealed class ChannelManager
{
    readonly Channel<InputBatch> _input =
        Channel.CreateUnbounded<InputBatch>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });

    /// <summary>Main's end of the input channel: one batch per pump that produced intents.</summary>
    public ChannelWriter<InputBatch> InputWriter => _input.Writer;

    /// <summary>The logic thread's end of the input channel.</summary>
    public ChannelReader<InputBatch> InputReader => _input.Reader;
}
