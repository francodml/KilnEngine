using System.Numerics;
using Kiln.Render.Backends;
using Kiln.Render.Commands;

namespace Kiln.Render;

/// <summary>
/// Owns the render thread's frame and the backend that executes it (§7, §8, D040, D071).
/// </summary>
/// <remarks>
/// <para>
/// Each frame it records a command list and has the backend execute it. In Kiln track step 1 a
/// frame is a clear and a present. TODO(§7): the render scene, frame draw lists, passes and
/// extraction feed the list in step 2.
/// </para>
/// <para>
/// Render thread only, from <see cref="Initialise"/> to <see cref="Dispose"/>. It holds no window
/// or API knowledge; the backend it was given does.
/// </para>
/// </remarks>
public sealed class RenderManager : IDisposable
{
    readonly IRenderBackend _backend;
    readonly Vector4 _clearColour;
    readonly RenderCommandList _commands = new();

    public RenderManager(IRenderBackend backend, Vector4 clearColour)
    {
        ArgumentNullException.ThrowIfNull(backend);
        _backend = backend;
        _clearColour = clearColour;
    }

    /// <summary>Lets the backend take its API context on the calling (render) thread.</summary>
    public void Initialise() => _backend.Initialise();

    /// <summary>Records and executes one frame.</summary>
    public void RenderFrame()
    {
        _commands.Reset();
        _commands.Clear(_clearColour);
        _commands.Present();
        _backend.Execute(_commands);
    }

    /// <summary>Disposes the backend. Call on the render thread, so API objects are released where their context is current.</summary>
    public void Dispose() => _backend.Dispose();
}
