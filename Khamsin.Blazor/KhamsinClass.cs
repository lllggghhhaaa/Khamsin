namespace Khamsin;

/// <summary>
/// A component parameter that accepts utility classes using Tailwind-compatible syntax. Implicitly
/// convertible from <see cref="string"/>; combining two values merges them with conflict
/// resolution, later winning.
/// </summary>
public readonly struct KhamsinClass(string? value) : IEquatable<KhamsinClass>
{
    public static readonly KhamsinClass Empty = new(string.Empty);

    /// <summary>Never null, including for <c>default(KhamsinClass)</c>.</summary>
    public string Value
    {
        get => field ?? string.Empty;
    } = value;

    public bool IsEmpty => Value.Length == 0;

    public static implicit operator KhamsinClass(string? value) => new(value);

    /// <summary>Merges two class lists; <paramref name="right"/> wins on conflict.</summary>
    public static KhamsinClass operator +(KhamsinClass left, KhamsinClass right)
        => new(KhamsinMerger.Merge(left.Value, right.Value));

    /// <summary>Applies consumer overrides to a component's defaults.</summary>
    public static KhamsinClass Merge(KhamsinClass defaults, KhamsinClass overrides) => defaults + overrides;

    /// <summary>Merges any number of class lists in one pass; later values win.</summary>
    public static KhamsinClass Join(params KhamsinClass[]? values)
    {
        if (values is null || values.Length == 0)
            return Empty;

        var lists = new string?[values.Length];
        for (var i = 0; i < values.Length; i++)
            lists[i] = values[i].Value;

        return new KhamsinClass(KhamsinMerger.Merge(lists));
    }

    public bool Equals(KhamsinClass other) => string.Equals(Value, other.Value, StringComparison.Ordinal);

    public override bool Equals(object? obj) => obj is KhamsinClass other && Equals(other);

    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Value);

    public override string ToString() => Value;

    public static bool operator ==(KhamsinClass left, KhamsinClass right) => left.Equals(right);

    public static bool operator !=(KhamsinClass left, KhamsinClass right) => !left.Equals(right);
}
