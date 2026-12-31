using Silk.NET.Windowing;

namespace Kiln.Host.Input;

/// <summary>
/// Tracks the window's input devices and builds the input state each step receives (§9, KR-21).
/// </summary>
/// <remarks>
/// <para>
/// Owns the Silk input context for the window: the connected keyboards, mice and gamepads, and
/// devices as they connect and disconnect. Between steps it accumulates what they report: edges
/// (pressed and released), levels (held state, position), and deltas (mouse movement, wheel).
/// Accumulation is what lets an edge that starts and ends between two steps still reach the
/// simulation, and reach it once (§9).
/// </para>
/// <para>
/// Main thread only, like the window. Device events arrive during
/// <see cref="Threading.WindowPresentation"/>'s pump (<c>IWindow.DoEvents</c>), not through
/// <c>IWindow.Update</c>, which the manual pump never raises. At the end of a pump, the
/// accumulated state becomes the <c>InputFrame</c> carried in that pump's
/// <see cref="InputBatch"/>, and accumulation starts over.
/// </para>
/// <para>
/// Placeholder: no body yet. TODO(§9): device tracking, accumulation, and the frame hand-off land
/// in Kiln track step 4 (KR-21), with the <c>Input.Mouse</c> and <c>Input.Keyboard</c> accessors.
/// Until then every step's input frame is empty.
/// </para>
/// </remarks>
internal sealed class InputManager
{
    readonly IWindow _window;

    public InputManager(IWindow window) => _window = window;
}
