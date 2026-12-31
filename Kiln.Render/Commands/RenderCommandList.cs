using System.Numerics;

namespace Kiln.Render.Commands;

/// <summary>The operations a render command can name (§8, D041).</summary>
/// <remarks>
/// Scaffold. Fixed: a command names an operation, never an API call. TODO(§8): the rest of the
/// vocabulary (uploads, programs, targets, viewports, materials, draws, releases) lands in Kiln
/// track step 2.
/// </remarks>
public enum RenderCommandKind
{
    /// <summary>Clears the current target to <see cref="RenderCommand.Colour"/>.</summary>
    Clear,

    /// <summary>Ends the frame: the backend swaps or presents.</summary>
    Present,
}

/// <summary>One recorded command. Fields a kind does not use are default.</summary>
public readonly record struct RenderCommand(RenderCommandKind Kind, Vector4 Colour);

/// <summary>
/// A frame's render commands, in order: the engine's only vocabulary for what the GPU does, and
/// the only seam between <c>Kiln.Render</c> and a backend (§8, D041, D071).
/// </summary>
/// <remarks>
/// Recorded and consumed on the render thread only. Presenting is a command too, so a backend has
/// no side channel: everything it does arrives through a list.
/// </remarks>
public sealed class RenderCommandList
{
    readonly List<RenderCommand> _commands = [];

    /// <summary>The recorded commands, valid until the next <see cref="Reset"/>.</summary>
    public ReadOnlySpan<RenderCommand> Commands => System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_commands);

    public void Clear(Vector4 colour) => _commands.Add(new RenderCommand(RenderCommandKind.Clear, colour));

    public void Present() => _commands.Add(new RenderCommand(RenderCommandKind.Present, default));

    /// <summary>Empties the list for the next frame, keeping its storage.</summary>
    public void Reset() => _commands.Clear();
}
