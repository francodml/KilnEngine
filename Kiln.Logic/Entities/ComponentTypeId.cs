namespace Kiln.Logic.Entities;

/// <summary>
/// Identifies a registered component type. Assigned by
/// <see cref="World.RegisterComponent{T}"/> in registration order, and used as the bit position
/// in an entity's presence mask.
/// </summary>
public readonly record struct ComponentTypeId(ushort Value)
{
    public override string ToString() => $"ComponentType({Value})";
}
