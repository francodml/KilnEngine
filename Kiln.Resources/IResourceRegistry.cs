namespace Kiln.Resources;

/// <summary>
/// Where a game registers its resource provider and decoders, during
/// <c>IGame.ConfigureResources</c> (§3, KR-12).
/// </summary>
/// <remarks>
/// Scaffold with no members. It exists now so that <c>IGame</c> has its final shape and does not
/// change again when resources land. TODO(§3): provider and decoder registration land in Kiln
/// track step 2 (KR-12).
/// </remarks>
public interface IResourceRegistry
{
}
