namespace Khamsin;

public enum UtilityKind
{
    Static,
    Spacing,
    Color,
    Enum,
    Arbitrary
}

/// <summary>What a <c>/modifier</c> after a named value means for a utility.</summary>
public enum UtilityModifier
{
    /// <summary>The utility takes no modifier (colors handle their own <c>/opacity</c>).</summary>
    None,

    /// <summary><c>text-sm/6</c>: the modifier sets the line height.</summary>
    LineHeight,

    /// <summary><c>shadow-lg/20</c>: the modifier sets the alpha of the built-in shadow color.</summary>
    Alpha,

    /// <summary><c>bg-linear-to-r/oklch</c>: the modifier sets the gradient's color interpolation.</summary>
    Interpolation,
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
        string? childDeclarations = null,
        UtilityModifier modifier = UtilityModifier.None,
        string? fractionTemplate = null,
        bool negatesValues = false,
        bool breakpointContainer = false,
        bool acceptsPercentage = false)
    {
        AcceptsPercentage = acceptsPercentage;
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
        Modifier = modifier;
        FractionTemplate = fractionTemplate;
        NegatesValues = negatesValues;
        BreakpointContainer = breakpointContainer;
    }

    /// <summary>How a <c>/modifier</c> after a named value is read.</summary>
    public UtilityModifier Modifier { get; }

    /// <summary>
    /// Template for ratio values (<c>aspect-3/2</c>, <c>flex-1/2</c>); falls back to the base
    /// template when null.
    /// </summary>
    public string? FractionTemplate { get; }

    /// <summary>Negative named values negate every declaration value: <c>-tracking-wide</c>.</summary>
    public bool NegatesValues { get; }

    /// <summary>
    /// The <c>container</c> utility: besides its own rule it emits one max-width rule per theme
    /// breakpoint.
    /// </summary>
    public bool BreakpointContainer { get; }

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

    /// <summary>Accepts any whole percentage (<c>from-31%</c>) through <see cref="Template"/>.</summary>
    public bool AcceptsPercentage { get; }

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

        if (Modifier != UtilityModifier.None && TryBindModified(remainder, negative, theme, out bound))
            return true;

        return TryBindCore(remainder, negative, theme, out bound);
    }

    private bool TryBindCore(string remainder, bool negative, Theme theme, out BoundValue bound)
    {
        bound = default;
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
                    var number = AcceptsNumber && Template is not null && IsCanonicalNumber(remainder);
                    var ratio = AcceptsFraction && (FractionTemplate ?? Template) is not null && IsCanonicalRatio(remainder);
                    var percent = AcceptsPercentage && Template is not null && IsCanonicalPercentage(remainder);
                    if (!number && !ratio && !percent)
                        return false;
                }

                // Only numbers negate (-z-10, never -z-auto), unless the entry negates its named
                // values (-tracking-wide).
                if (negative && (!AllowNegative ||
                                 !(IsCanonicalNumber(remainder) || NegatesValues && Values is not null && Values.ContainsKey(remainder))))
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

    /// <summary>
    /// Binds <c>sm/6</c> or <c>lg/20</c>: a named value followed by a modifier. The modifier is
    /// validated here and applied when the declarations are built.
    /// </summary>
    private bool TryBindModified(string remainder, bool negative, Theme theme, out BoundValue bound)
    {
        bound = default;
        var slash = IndexOfTopLevelSlash(remainder);
        if (slash < 0 || slash == remainder.Length - 1)
            return false;

        var modifier = remainder.Substring(slash + 1);
        if (!IsValidModifier(modifier))
            return false;

        // A bare utility (bg-radial, shadow) reaches here as "/oklch": the empty value is its own.
        var value = remainder.Substring(0, slash);
        if (value.IndexOf('/') >= 0 || !TryBindCore(value, negative, theme, out var inner))
            return false;

        // Named values take any modifier; text-[14px]/6 also takes a line height.
        var named = !inner.Arbitrary && !inner.CssVariable && Values is not null && Values.ContainsKey(value);
        var numbered = Modifier == UtilityModifier.Interpolation && AcceptsNumber && IsCanonicalNumber(value);
        if (!named && !numbered && (Modifier != UtilityModifier.LineHeight || !(inner.Arbitrary || inner.CssVariable)))
            return false;

        bound = inner with { Modifier = modifier };
        return true;
    }

    private bool IsValidModifier(string modifier)
    {
        if (modifier.Length > 2 && modifier[0] == '[' && modifier[modifier.Length - 1] == ']')
            return ArbitraryValue.TryParseToken(modifier, out _);

        return Modifier switch
        {
            UtilityModifier.Alpha => IsValidOpacity(modifier),
            UtilityModifier.LineHeight => LineHeights.ContainsKey(modifier) || SpacingScale.IsKnown(modifier),
            UtilityModifier.Interpolation => Interpolations.ContainsKey(modifier),
            _ => false,
        };
    }

    /// <summary>Gradient interpolation modifiers and the <c>in …</c> clause each one adds.</summary>
    internal static readonly Dictionary<string, string> Interpolations = new(StringComparer.Ordinal)
    {
        ["srgb"] = "in srgb",
        ["hsl"] = "in hsl",
        ["oklab"] = "in oklab",
        ["oklch"] = "in oklch",
        ["longer"] = "in oklch longer hue",
        ["shorter"] = "in oklch shorter hue",
        ["increasing"] = "in oklch increasing hue",
        ["decreasing"] = "in oklch decreasing hue",
    };

    /// <summary>Tailwind's leading scale, used by the <c>text-sm/loose</c> modifier.</summary>
    internal static readonly Dictionary<string, string> LineHeights = new(StringComparer.Ordinal)
    {
        ["none"] = "1",
        ["tight"] = "1.25",
        ["snug"] = "1.375",
        ["normal"] = "1.5",
        ["relaxed"] = "1.625",
        ["loose"] = "2",
    };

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

        // inherit is a CSS keyword, not a theme color, and takes no opacity.
        var inherit = token == "inherit";
        if (inherit ? modifier is not null : !theme.IsKnownColor(token))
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

        // bg-red-500/(--opacity): the opacity comes from a custom property.
        if (modifier.Length > 2 && modifier[0] == '(' && modifier[modifier.Length - 1] == ')')
            return UtilityCss.TryUnwrapCssVariable(modifier, out _);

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

    /// <summary><c>0%</c>, <c>31%</c> or <c>150%</c>: a canonical integer followed by a percent sign.</summary>
    internal static bool IsCanonicalPercentage(string value)
        => value.Length > 1 && value[value.Length - 1] == '%' && IsCanonicalNumber(value.Substring(0, value.Length - 1));

    /// <summary><c>3/2</c> or <c>16/9</c>: two canonical integers, the divisor not zero.</summary>
    internal static bool IsCanonicalRatio(string value)
    {
        var slash = value.IndexOf('/');
        if (slash <= 0 || slash == value.Length - 1)
            return false;

        var divisor = value.Substring(slash + 1);
        return IsCanonicalNumber(value.Substring(0, slash)) && IsCanonicalNumber(divisor) && divisor != "0";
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