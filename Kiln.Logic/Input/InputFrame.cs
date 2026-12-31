namespace Kiln.Logic.InputModule;

// The namespace is plural on purpose: a namespace Kiln.Logic.Input would collide with the
// Input accessor class inside Kiln.Logic.

/// <summary>
/// The device snapshot one step receives (§9): immutable once published, recorded in the
/// replay record next to the intents.
/// </summary>
/// <remarks>
/// Scaffold. What is fixed: one frame per step, immutable, part of <see cref="StepInput"/>.
/// TODO(§9): the device fields (keys, mouse, pads, text, pre-consumed mask) land with the
/// <c>Input</c> accessor's device members in Kiln track step 4 (KR-21). Until then the frame
/// carries no device state.
/// </remarks>
public sealed class InputFrame
{
    /// <summary>A frame with no device state, for steps that received no input.</summary>
    public static InputFrame Empty { get; } = new(0);

    public InputFrame(long tick) => Tick = tick;

    /// <summary>The step the frame belongs to; 0 when it was not stamped.</summary>
    public long Tick { get; }
}
