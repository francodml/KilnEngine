using Kiln.Render.Backends;
using Kiln.Render.Commands;
using Silk.NET.Core;
using Silk.NET.Core.Contexts;
using Silk.NET.OpenGL;
using Silk.NET.Windowing;

namespace Kiln.Render.OpenGL;

/// <summary>
/// The OpenGL backend: executes render command lists with GL (§8, D041, D071).
/// </summary>
/// <remarks>
/// <para>
/// The only type in the engine that knows what a GL context is. The host constructs it with its
/// window, as an <see cref="IGLContextSource"/>, and never calls it; <see cref="RenderManager"/>
/// owns it on the render thread.
/// </para>
/// <para>
/// <see cref="Initialise"/> makes the context current on the render thread (the host released it
/// from the main thread), loads GL through it, and sets the swap interval. Every other member runs
/// on that thread too. It touches only the context it was given, never other window state.
/// </para>
/// </remarks>
public sealed class OpenGLRenderBackend : IRenderBackend
{
	/// <summary>The name the host selects this backend by (D014).</summary>
	// TO DO FRANCODML @ 2026-10-12: Move this to IRenderBackend
	public const string Name = "opengl";

	/// <summary>The context version used when a game requests none (D073). Enough to clear and present.</summary>
	// TO DO FRANCODML @ 2026-10-12: Move this to IRenderBackend
	public const int DefaultMajor = 3, DefaultMinor = 3;

	/// <summary>The oldest context version this backend runs on (D073): core profile only.</summary>
	// TO DO FRANCODML @ 2026-10-12: Move this to IRenderBackend
	public const int MinimumMajor = 3, MinimumMinor = 3;

    /// <summary>
    /// The window context this backend needs for GL <paramref name="major"/>.<paramref name="minor"/>:
    /// core profile, forward-compatible (D071, D073). The host creates its window with it; it is
    /// the only place the host learns anything about GL, and it learns it from here.
    /// </summary>
    public static GraphicsAPI WindowApi(int major, int minor) =>
        new(ContextAPI.OpenGL, ContextProfile.Core, ContextFlags.ForwardCompatible, new APIVersion(major, minor));

    readonly IGLContextSource _contextSource;
    readonly bool _vsync;
    IGLContext? _context;
    GL? _gl;

    public OpenGLRenderBackend(IGLContextSource contextSource, bool vsync)
    {
        ArgumentNullException.ThrowIfNull(contextSource);
        _contextSource = contextSource;
        _vsync = vsync;
    }

    public void Initialise()
    {
        _context = _contextSource.GLContext
            ?? throw new InvalidOperationException("The window has no OpenGL context; it was not created for the OpenGL backend.");
        _context.MakeCurrent();
        _gl = GL.GetApi(_contextSource);
        _context.SwapInterval(_vsync ? 1 : 0);
    }

    public void Execute(RenderCommandList commands)
    {
        var gl = _gl ?? throw new InvalidOperationException("Initialise must run before Execute.");

        foreach (ref readonly var command in commands.Commands)
        {
            // TO DO FRANCODML @ 2026-10-12: Modularize. This render backend has no facilities.
            // This switch statement should not grow.
            switch (command.Kind)
            {
                case RenderCommandKind.Clear:
                    gl.ClearColor(command.Colour.X, command.Colour.Y, command.Colour.Z, command.Colour.W);
                    gl.Clear(ClearBufferMask.ColorBufferBit);
                    break;
                case RenderCommandKind.Present:
                    _context!.SwapBuffers();
                    break;
                default:
                    throw new NotSupportedException($"The OpenGL backend does not execute {command.Kind} yet.");
            }
        }
    }

    public void Dispose()
    {
        _gl?.Dispose();
        _gl = null;
    }
}
