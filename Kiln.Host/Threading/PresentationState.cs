namespace Kiln.Host.Threading;

/// <summary>
/// What the render thread needs to know about the window, published by the main thread through a
/// <see cref="Mailbox{T}"/> (§2, KR-25).
/// </summary>
/// <remarks>
/// The window is main-thread state; the render thread never reads it directly. TODO(§7): the
/// size reaches the GPU as a viewport command in Kiln track step 2.
/// </remarks>
internal sealed record PresentationState(int Width, int Height, bool Minimized);
