using Kiln.Render.Commands;

namespace Kiln.Render.Backends;

/// <summary>
/// Executes render command lists against one graphics API (§8, D041, D071).
/// </summary>
/// <remarks>
/// <para>
/// Each backend lives in its own <c>Kiln.Render.&lt;api&gt;</c> project, the only place that API's
/// symbols appear, and is the only thing that knows its API's context. The host constructs one
/// with its window and hands it to <see cref="RenderManager"/>, which owns it; the host never
/// calls it.
/// </para>
/// <para>
/// Every member is called on the render thread. <see cref="Initialise"/> runs once, before the
/// first <see cref="Execute"/>, and takes the API context on that thread. <see cref="IDisposable.Dispose"/>
/// runs on the same thread, while the context is still current.
/// </para>
/// </remarks>
public interface IRenderBackend : IDisposable
{
    void Initialise();

    void Execute(RenderCommandList commands);

    public string Name { get; }
}
