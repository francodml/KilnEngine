using Kiln.Logic.InputModule;

namespace Kiln.Host.Input;

/// <summary>
/// What main captured in one pump, on its way to the logic thread: the one payload of the input
/// channel (§2, §9, KR-04, KR-25, D074).
/// </summary>
/// <remarks>
/// Never written after it is posted. The logic thread merges every batch waiting at a wake-up into
/// that wake-up's first step, so a batch reaches exactly one step.
/// TODO(§9): the <c>InputFrame</c> that <see cref="InputManager"/> accumulates joins the batch with
/// device capture (KR-21).
/// </remarks>
internal sealed record InputBatch(Intent[] Intents);
