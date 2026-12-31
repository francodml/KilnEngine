namespace Kiln.Logic.Entities;

/// <summary>
/// Identifies an <see cref="EntityGroup"/>: a membership and persistence set.
/// </summary>
public readonly record struct GroupId(uint Value)
{
    public static readonly GroupId None = default;

    public bool IsNone => Value == 0;

    public override string ToString() => IsNone ? "Group(none)" : $"Group({Value})";
}
