namespace Kiln.Resources;

/// <summary>
/// The engine's <see cref="IResourceRegistry"/>. Below the host on purpose (D013), so a tool or a
/// test can compose resources without referencing <c>Kiln.Host</c>.
/// </summary>
/// <remarks>Scaffold. TODO(§3): registration lands in Kiln track step 2 (KR-12).</remarks>
public sealed class ResourceRegistry : IResourceRegistry
{
}
