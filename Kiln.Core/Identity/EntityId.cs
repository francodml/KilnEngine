namespace Kiln.Core.Identity;

/// <summary>
/// A handle to an entity. <see cref="Index"/> addresses a slot; <see cref="Generation"/>
/// distinguishes successive occupants of that slot.
/// </summary>
/// <remarks>
/// Destroying an entity bumps the slot's generation, so an id held across the destroy
/// fails <see cref="World.IsAlive"/> instead of silently addressing whatever entity
/// reused the slot. Generations start at 1, so <c>default(EntityId)</c> is never live.
/// </remarks>
public readonly record struct EntityId(uint Index, uint Generation)
{
    public static readonly EntityId None = default;

    public bool IsNone => Generation == 0;

    public override string ToString() => IsNone ? "Entity(None)" : $"Entity(id:{Index}:gen:{Generation})";
}
