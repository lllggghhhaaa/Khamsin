namespace Khamsin;

public enum UtilityKind
{
    Static,
    Spacing,
    Color,
    Enum,
    Arbitrary
}

/// <summary>
/// One declarative registry entry. An entry describes how to bind a value and which conflict group
/// it belongs to; the CSS shape is a template with a single <c>{v}</c> placeholder.
/// </summary>
public sealed class UtilityEntry
{
    internal UtilityEntry(
        string prefix,
        UtilityKind kind,
        string group,
        int order,
        string? template = null,
        Dictionary<string, string>? values = null,
        Dictionary<string, string>? keywords = null,
        bool allowNegative = false,
        bool acceptsNumber = false,
        bool acceptsArbitrary = true,
        bool acceptsFraction = false,
        string? childSelector = null,
        string? arbitraryTemplate = null,
        bool acceptsLabel = false,
        string[]? arbitraryTypes = null,
        string[]? arbitraryInferenceTypes = null,
        bool arbitraryFallback = false,
        bool arbitraryNumberToLength = false,
        string? numberScale = null,
        string? childDeclarations = null)
    {
        Prefix = prefix ?? throw new ArgumentNullException(nameof(prefix));
        Kind = kind;
        Group = group ?? throw new ArgumentNullException(nameof(group));
        Order = order;
        Template = template;
        Values = values;
        Keywords = keywords;
        AllowNegative = allowNegative;
        AcceptsNumber = acceptsNumber;
        AcceptsArbitrary = acceptsArbitrary;
        AcceptsFraction = acceptsFraction;
        ChildSelector = childSelector;
        ArbitraryTemplate = arbitraryTemplate;
        AcceptsLabel = acceptsLabel;
        ArbitraryTypes = arbitraryTypes;
        ArbitraryInferenceTypes = arbitraryInferenceTypes ?? arbitraryTypes;
        ArbitraryFallback = arbitraryFallback;
        ArbitraryNumberToLength = arbitraryNumberToLength;
        NumberScale = numberScale;
        ChildDeclarations = childDeclarations;
    }

    public string Prefix { get; }

    public UtilityKind Kind { get; }

    /// <summary>Conflict path such as <c>padding/x</c>; a parent group shadows its descendants.</summary>
    public string Group { get; }

    /// <summary>Emission order inside a layer/variant bucket.</summary>
    public int Order { get; }

    public string? Template { get; }

    /// <summary>Declaration template used for arbitrary and CSS-variable values.</summary>
    public string? ArbitraryTemplate { get; }

    public IReadOnlyDictionary<string, string>? Values { get; }

    /// <summary>Extra literal values (for example <c>auto</c>, <c>full</c> or <c>max-w-md</c> tokens).</summary>
    public IReadOnlyDictionary<string, string>? Keywords { get; }

    public bool AllowNegative { get; }

    /// <summary>Accepts any bare integer value (for example <c>order-13</c>) beyond the fixed value map.</summary>
    public bool AcceptsNumber { get; }

    public bool AcceptsArbitrary { get; }

    public bool AcceptsFraction { get; }

    /// <summary>Accepts an open-ended label remainder (used by <c>@container/{name}</c>).</summary>
    public bool AcceptsLabel { get; }

    /// <summary>Optional child selector used by space utilities, e.g. <c>&gt;*+*</c>.</summary>
    public string? ChildSelector { get; }

    /// <summary>
    /// Declarations of a nested <c>&amp; sel {'{'}</c> block, emitted as their own rule under
    /// <see cref="ChildSelector"/>; when null the entry's declarations ride the child selector.
    /// </summary>
    public string? ChildDeclarations { get; }

    /// <summary>
    /// Tailwind type hints this entry claims. When a candidate carries a hint from this list it is
    /// selected over every other shape in the same family (for example <c>text-[length:2rem]</c>).
    /// </summary>
    public IReadOnlyList<string>? ArbitraryTypes { get; }

    /// <summary>
    /// Data types used to infer an unhinted arbitrary value. Usually the same as
    /// <see cref="ArbitraryTypes"/>, but background length values infer as positions while the
    /// explicit <c>length:</c> hint selects a background size.
    /// </summary>
    public IReadOnlyList<string>? ArbitraryInferenceTypes { get; }

    /// <summary>Catch-all shape for unknown hints and values no inference predicate claims.</summary>
    public bool ArbitraryFallback { get; }

    /// <summary>Bare numbers are lengths and receive a <c>px</c> unit (stroke/outline widths).</summary>
    public bool ArbitraryNumberToLength { get; }

    /// <summary>
    /// Factor applied to bare-number values at emission (the <c>calc(--value(integer) * f)</c>
    /// idiom); <c>null</c> leaves the raw digits. The formatted result mirrors the factor's
    /// leading-zero style, so <c>* 0.01</c> yields <c>0.75</c> and <c>* .01</c> yields <c>.75</c>.
    /// </summary>
    public string? NumberScale { get; }

    internal bool HasArbitraryType(string type)
    {
        if (ArbitraryTypes is null)
            return false;

        foreach (var candidate in ArbitraryTypes)
            if (string.Equals(candidate, type, StringComparison.Ordinal))
                return true;

        return false;
    }

    internal bool TryBind(string remainder, bool negative, Theme theme, out BoundValue bound)
    {
        bound = default;
        if (negative && !AllowNegative)
            return false;

        if (remainder.Length == 0)
        {
            if (negative)
                return false;

            if (Values is null || !Values.TryGetValue(string.Empty, out _)) return false;
            
            bound = new BoundValue(string.Empty, null, false, false);
            return true;
        }

        if (TryReadArbitrary(remainder, out var arbitrary, out _))
        {
            if (!AcceptsArbitrary)
                return false;

            if (arbitrary)
            {
                if (!ArbitraryValue.TryParseToken(remainder, out var token))
                    return false;

                var priority = ArbitrationPriority(token, out var numberToLength);
                if (priority <= 0)
                    return false;

                bound = new BoundValue(remainder, null, true, false, priority, numberToLength);
                return true;
            }

            if (ArbitraryTypes is not null && !ArbitraryFallback)
                return false;

            bound = new BoundValue(remainder, null, false, true, 100, false);
            return true;
        }

        switch (Kind)
        {
            case UtilityKind.Static:
                if (AcceptsLabel && IsValidUtilityLabel(remainder))
                {
                    bound = new BoundValue(remainder, null, false, false);
                    return true;
                }

                return false;

            case UtilityKind.Spacing:
                if (negative && Keywords != null && Keywords.ContainsKey(remainder))
                    return false;

                if (Keywords is not null && Keywords.TryGetValue(remainder, out _) ||
                    AcceptsFraction && SpacingScale.TryFormatFraction(remainder, negative, out _))
                {
                    bound = new BoundValue(remainder, null, false, false);
                    return true;
                }

                if (!SpacingScale.IsKnown(remainder))
                    return false;

                bound = new BoundValue(remainder, null, false, false);
                return true;

            case UtilityKind.Enum:
                if (Values is null || !Values.ContainsKey(remainder))
                {
                    if (!AcceptsNumber || Template is null || !IsCanonicalNumber(remainder))
                        return false;
                }

                if (negative && !AllowNegative)
                    return false;

                bound = new BoundValue(remainder, null, false, false);
                return true;

            case UtilityKind.Color:
                return TryBindColor(remainder, theme, out bound);

            case UtilityKind.Arbitrary:
            default:
                return false;
        }
    }

    private bool TryBindColor(string remainder, Theme theme, out BoundValue bound)
    {
        bound = default;
        var slash = IndexOfTopLevelSlash(remainder);
        var token = slash < 0 ? remainder : remainder.Substring(0, slash);
        var modifier = slash < 0 ? null : remainder.Substring(slash + 1);

        if (modifier is not null && !IsValidOpacity(modifier))
            return false;

        if (token.Length == 0)
            return false;

        var isArbitrary = token[0] == '[' && token[token.Length - 1] == ']';
        var isCssVariable = token[0] == '(' && token[token.Length - 1] == ')';
        if (isArbitrary)
        {
            if (!ArbitraryValue.TryParseToken(token, out var arbitraryToken))
                return false;

            var priority = ArbitrationPriority(arbitraryToken, out _);
            if (priority <= 0)
                return false;

            bound = new BoundValue(token, modifier, true, false, priority, false);
            return true;
        }

        if (isCssVariable)
        {
            if (ArbitraryTypes is not null && !ArbitraryFallback)
                return false;

            bound = new BoundValue(token, modifier, false, true, 100, false);
            return true;
        }

        if (!theme.IsKnownColor(token))
            return false;

        bound = new BoundValue(token, modifier, false, false, 10_000, false);
        return true;
    }

    /// <summary>
    /// Scores an arbitrary token for this entry. Higher wins inside one prefix: explicit hint
    /// match, then a value inferred by one of the entry's types, then the family default. Entries
    /// without a type list accept anything so custom and single-shape utilities keep working.
    /// </summary>
    private int ArbitrationPriority(ArbitraryToken token, out bool numberToLength)
    {
        numberToLength = false;
        if (ArbitraryTypes is null)
            return 200;

        if (token.Hint is not null)
        {
            if (!HasArbitraryType(token.Hint))
                return ArbitraryFallback ? 100 : 0;

            numberToLength = ArbitraryNumberToLength &&
                             string.Equals(token.Hint, "number", StringComparison.Ordinal) &&
                             ArbitraryValue.IsNumber(token.Decoded);
            return 500;
        }

        if (ArbitraryInferenceTypes is not null)
        {
            foreach (var type in ArbitraryInferenceTypes)
            {
                if (!ArbitraryValue.Matches(type, token.Decoded))
                    continue;

                numberToLength = ArbitraryNumberToLength &&
                                 string.Equals(type, "number", StringComparison.Ordinal) &&
                                 ArbitraryValue.IsNumber(token.Decoded);
                return 300;
            }
        }

        return ArbitraryFallback ? 100 : 0;
    }

    private static bool IsValidOpacity(string modifier)
    {
        if (modifier.Length > 2 && modifier[0] == '[' && modifier[modifier.Length - 1] == ']')
            return true;

        if (modifier.Length == 0)
            return false;

        if (modifier.Any(t => !char.IsDigit(t)))
            return false;

        return int.TryParse(modifier, out var value) && value is >= 0 and <= 100;
    }

    internal static bool IsValidUtilityLabel(string label)
    {
        if (label.Length is 0 or > 64)
            return false;

        foreach (var c in label)
            if (c is not (>= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '-' or '_'))
                return false;

        return true;
    }

    /// <summary>A bare canonical non-negative integer such as <c>0</c>, <c>13</c> or <c>99</c>; no sign, leading zeros or separators.</summary>
    private static bool IsCanonicalNumber(string value)
    {
        if (value.Length is 0 or > 9)
            return false;

        if (value[0] == '0' && value.Length > 1)
            return false;

        foreach (var c in value)
            if (c is < '0' or > '9')
                return false;

        return true;
    }

    internal static bool TryReadArbitrary(string text, out bool isArbitrary, out bool isCssVariable)
    {
        if (text.Length > 2 && text[0] == '[' && text[text.Length - 1] == ']')
        {
            isArbitrary = true;
            isCssVariable = false;
            return true;
        }

        if (text.Length > 2 && text[0] == '(' && text[text.Length - 1] == ')')
        {
            isArbitrary = false;
            isCssVariable = true;
            return true;
        }

        isArbitrary = false;
        isCssVariable = false;
        return false;
    }

    /// <summary>Finds the last slash that is not inside a delimiter pair.</summary>
    private static int IndexOfTopLevelSlash(string text) => CssSyntax.LastIndexOfTopLevel(text, '/');
}

internal readonly record struct BoundValue(
    string Value,
    string? Modifier,
    bool Arbitrary,
    bool CssVariable,
    int Priority = 0,
    bool NumberToLength = false);