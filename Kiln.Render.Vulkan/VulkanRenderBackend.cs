using Kiln.Render.Backends;
using Kiln.Render.Commands;

namespace Kiln.Render.Vulkan;

/// <summary>
/// The Vulkan backend (§8, D071).
/// </summary>
/// <remarks>
/// Scaffold: not shipped by the host and not selectable yet (only OpenGL ships today). Like
/// the OpenGL backend, it will be constructed with the window's Vulkan surface source and will be
/// the only place a Vulkan symbol appears. TODO(§8): implement when the host ships it.
/// </remarks>
public sealed class VulkanRenderBackend : IRenderBackend
{
    public string Name => "Vulkan";
    public void Initialise() => throw new NotSupportedException("The Vulkan backend is not implemented yet.");

    public void Execute(RenderCommandList commands) => throw new NotSupportedException("The Vulkan backend is not implemented yet.");

    public void Dispose()
    {
    }
}
