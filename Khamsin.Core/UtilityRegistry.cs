namespace Khamsin;

/// <summary>
/// The utility table shared by the build-time emitter and the runtime merger. Lookup tries the
/// longest matching prefix first, then each entry declared for that prefix, so one prefix can host
/// several shapes (for example <c>text-sm</c>, <c>text-center</c> and <c>text-ocean-600</c>).
/// </summary>
public sealed class UtilityRegistry
{
    private readonly Theme _theme;
    private readonly Dictionary<string, List<UtilityEntry>> _byPrefix;
    private readonly string[] _prefixes;

    public UtilityRegistry(Theme theme, IReadOnlyList<UtilityDefinition>? customUtilities = null)
    {
        _theme = theme ?? throw new ArgumentNullException(nameof(theme));
        Variants = VariantRegistry.Create(theme);

        var entries = BuiltInTable.Create(theme, customUtilities);
        _byPrefix = new Dictionary<string, List<UtilityEntry>>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            if (!_byPrefix.TryGetValue(entry.Prefix, out var list))
            {
                list = [];
                _byPrefix.Add(entry.Prefix, list);
            }

            list.Add(entry);
        }

        _prefixes = new string[_byPrefix.Count];
        _byPrefix.Keys.CopyTo(_prefixes, 0);
        Array.Sort(_prefixes, static (left, right) =>
        {
            var byLength = right.Length.CompareTo(left.Length);
            return byLength != 0 ? byLength : string.CompareOrdinal(left, right);
        });
    }

    public static UtilityRegistry Default => DefaultRegistry.Instance;

    public Theme Theme => _theme;

    public VariantRegistry Variants { get; }

    public IEnumerable<UtilityEntry> Entries => _byPrefix.Values.SelectMany(list => list);

    public bool TryParse(string raw, out ParsedClass parsed, out ClassParseError? error)
        => ClassParser.TryParse(raw, this, out parsed, out error);

    public bool IsKnown(string raw) => TryParse(raw, out _, out _);

    /// <summary>
    /// True when a token is shaped like one of this registry's utilities (a known prefix followed
    /// by a value) even though the registry cannot bind it. Author class names remain an open
    /// namespace, but tokens with this shape are almost always typos of real utilities rather than
    /// component classes, so callers that collect class attributes diagnose them.
    /// </summary>
    public bool IsUtilityShaped(string raw)
    {
        if (string.IsNullOrEmpty(raw))
            return false;

        var segments = ClassParser.SplitVariants(raw);
        if (segments is null || segments.Count == 0)
            return false;

        var body = segments[segments.Count - 1];
        if (body.Length > 0 && body[0] == '!') body = body.Substring(1);
        if (body.Length > 0 && body[body.Length - 1] == '!') body = body.Substring(0, body.Length - 1);
        if (body.Length > 0 && body[0] == '-') body = body.Substring(1);

        if (body.Length == 0)
            return false;

        foreach (var prefix in _prefixes)
        {
            if (body.Length <= prefix.Length || !body.StartsWith(prefix, StringComparison.Ordinal))
                continue;

            if (body[prefix.Length] is '-' or '[' or '(')
                return true;
        }

        return false;
    }

    internal bool TryResolveBody(string body, bool negative, out UtilityEntry entry, out BoundValue bound)
    {
        entry = null!;
        bound = default;

        foreach (var prefix in _prefixes)
        {
            if (body.Length < prefix.Length)
                continue;

            string remainder;
            if (body.Length == prefix.Length)
            {
                if (!string.Equals(body, prefix, StringComparison.Ordinal))
                    continue;

                remainder = string.Empty;
            }
            else
            {
                // A prefix ending in '/' already carries its separator (for example "@container/");
                // every other prefix is followed by the conventional dash.
                if (!body.StartsWith(prefix, StringComparison.Ordinal))
                    continue;

                if (prefix[prefix.Length - 1] == '/')
                {
                    remainder = body.Substring(prefix.Length);
                }
                else if (body[prefix.Length] == '/')
                {
                    // A bare utility with a modifier: bg-radial/oklch, shadow/20.
                    remainder = body.Substring(prefix.Length);
                }
                else
                {
                    if (body[prefix.Length] != '-')
                        continue;

                    remainder = body.Substring(prefix.Length + 1);
                }
            }

            var candidates = _byPrefix[prefix];
            UtilityEntry? bestEntry = null;
            BoundValue bestBound = default;
            var bestPriority = int.MinValue;
            foreach (var candidate in candidates)
            {
                if (!candidate.TryBind(remainder, negative, _theme, out var candidateBound))
                    continue;

                // A literal token always beats a competing arbitrary shape; within arbitrary
                // shapes the entry scores hint matches above inference above the family default.
                var priority = candidateBound.Arbitrary || candidateBound.CssVariable
                    ? candidateBound.Priority
                    : 10_000;
                if (priority <= bestPriority)
                    continue;

                bestPriority = priority;
                bestEntry = candidate;
                bestBound = candidateBound;
            }

            if (bestEntry is null)
                continue;

            entry = bestEntry;
            bound = bestBound;
            return true;
        }

        return false;
    }

    internal bool TryResolveBody(string body, out UtilityEntry entry, out BoundValue bound)
        => TryResolveBody(body, false, out entry, out bound);

    private static class DefaultRegistry
    {
        internal static readonly UtilityRegistry Instance = new(Theme.Default);
    }
}
