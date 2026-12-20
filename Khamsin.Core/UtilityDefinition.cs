using System.Collections.Generic;

namespace Khamsin;

/// <summary>Theme token families a token reference can bind to.</summary>
public enum UtilityTokenFamily
{
    None,
    Radius,
    Shadow,
    Text,
    Ease,
    Font,
    Container,
    Animation,
}

/// <summary>
/// One utility compiled from a declarative sheet. Definitions are theme-independent;
/// <see cref="Materialize"/> expands token families and composition tails into the runtime
/// <see cref="UtilityEntry"/> when a registry is built.
/// </summary>
public sealed class UtilityDefinition
{
    internal UtilityDefinition(UtilityKind kind, string prefix, string? group, string? template, int line)
    {
        Kind = kind;
        Prefix = prefix;
        Group = group;
        Template = template;
        Line = line;
    }

    public UtilityKind Kind { get; internal set; }

    public string Prefix { get; }

    /// <summary>Conflict path such as <c>padding/x</c>; from the family tree or the CSS property.</summary>
    public string? Group { get; internal set; }

    public string? Template { get; internal set; }

    internal string? Declarations { get; set; }

    public string? ArbitraryTemplate { get; internal set; }

    /// <summary>Template for ratio values such as <c>flex-1/2</c>; <c>{v}</c> is the ratio.</summary>
    public string? FractionTemplate { get; internal set; }

    /// <summary>Negative named values negate their declaration values (<c>-tracking-wide</c>).</summary>
    public bool NegatesValues { get; internal set; }

    /// <summary>Fixed value declarations in sheet order; the emitter ranks named values by index.</summary>
    public IReadOnlyList<KeyValuePair<string, string>>? Values { get; internal set; }

    /// <summary>Literal keyword values substituted into the template (spacing utilities).</summary>
    public IReadOnlyList<KeyValuePair<string, string>>? Keywords { get; internal set; }

    public bool AllowNegative { get; internal set; }

    public bool AcceptsNumber { get; internal set; }

    public bool AcceptsArbitrary { get; internal set; } = true;

    public bool AcceptsFraction { get; internal set; }

    public bool AcceptsPercentage { get; internal set; }

    public bool AcceptsLabel { get; internal set; }

    /// <summary>How a <c>/modifier</c> after a named value is read.</summary>
    public UtilityModifier Modifier { get; internal set; }

    /// <summary>Emits one max-width rule per breakpoint (the <c>container</c> utility).</summary>
    public bool BreakpointContainer { get; internal set; }

    public bool ArbitraryFallback { get; internal set; }

    public bool ArbitraryNumberToLength { get; internal set; }

    public string? ChildSelector { get; internal set; }

    /// <summary>Declarations of a nested <c>&amp; sel {'{'}</c> block, emitted as their own rule.</summary>
    public string? ChildDeclarations { get; internal set; }

    public IReadOnlyList<string>? ArbitraryTypes { get; internal set; }

    public IReadOnlyList<string>? ArbitraryInferenceTypes { get; internal set; }

    /// <summary>Explicit cascade-order fallback override; derived from sheet position when null.</summary>
    public int? Order { get; internal set; }

    public UtilityTokenFamily TokenFamily { get; internal set; }

    /// <summary>Declaration pattern for token-generated values; <c>{v}</c> is the token key.</summary>
    public string? TokenTemplate { get; internal set; }

    /// <summary>Shadow tokens derive their color-swapped twin into <c>{colored}</c>.</summary>
    public bool TokenColored { get; internal set; }

    /// <summary>Animation tokens substitute the token's shorthand value instead of its key.</summary>
    public bool TokenByValue { get; internal set; }

    /// <summary>Canonical composition tails appended to every declaration of the entry.</summary>
    public IReadOnlyList<string>? Composes { get; internal set; }

    /// <summary>
    /// Factor applied to bare-number values at emission (the <c>calc(--value(integer) * f)</c>
    /// idiom); the formatted result mirrors the factor's leading-zero style.
    /// </summary>
    public string? NumberScale { get; internal set; }

    /// <summary>The 1-based source line the entry starts on, for diagnostics.</summary>
    public int Line { get; }

    internal UtilityEntry Materialize(Theme theme, int filePosition)
    {
        Dictionary<string, string>? values;
        Dictionary<string, string>? keywords;
        if (Kind == UtilityKind.Static)
        {
            values = Declarations is null
                ? Copy(Values)
                : new Dictionary<string, string>(StringComparer.Ordinal) { [string.Empty] = Declarations };
            keywords = null;
        }
        else
        {
            values = MergeTokens(theme, Values, spaced: false);
            keywords = MergeTokens(theme, Keywords, spaced: true);
        }

        // Materialization is a pure view: a registry is built more than once per process, and
        // mutating the definition here would append the composition tail again each time.
        var template = Template;
        var arbitraryTemplate = ArbitraryTemplate;
        var fractionTemplate = FractionTemplate;
        if (Composes is { Count: > 0 })
        {
            if (fractionTemplate is not null)
                fractionTemplate += ";" + UtilityCompositions.Apply(string.Empty, Composes);
            if (template is not null)
                template += ";" + UtilityCompositions.Apply(string.Empty, Composes);
            if (arbitraryTemplate is not null)
                arbitraryTemplate += ";" + UtilityCompositions.Apply(string.Empty, Composes);
            if (values is not null)
                foreach (var key in values.Keys.ToList())
                    values[key] = UtilityCompositions.Apply(values[key], Composes);
        }

        return new UtilityEntry(
            Prefix,
            Kind,
            Group ?? Prefix,
            Order ?? filePosition,
            template: template,
            values: values,
            keywords: keywords,
            allowNegative: AllowNegative,
            acceptsNumber: AcceptsNumber,
            acceptsArbitrary: AcceptsArbitrary,
            acceptsFraction: AcceptsFraction,
            acceptsPercentage: AcceptsPercentage,
            childSelector: ChildSelector,
            arbitraryTemplate: arbitraryTemplate,
            acceptsLabel: AcceptsLabel,
            arbitraryTypes: (string[]?)ArbitraryTypes,
            arbitraryInferenceTypes: (string[]?)ArbitraryInferenceTypes,
            arbitraryFallback: ArbitraryFallback,
            arbitraryNumberToLength: ArbitraryNumberToLength,
            numberScale: NumberScale,
            childDeclarations: ChildDeclarations,
            modifier: Modifier,
            fractionTemplate: fractionTemplate,
            negatesValues: NegatesValues,
            breakpointContainer: BreakpointContainer);
    }

    private Dictionary<string, string>? MergeTokens(Theme theme, IReadOnlyList<KeyValuePair<string, string>>? pairs, bool spaced)
    {
        if (TokenFamily == UtilityTokenFamily.None || spaced != (Kind == UtilityKind.Spacing))
            return Copy(pairs);

        var target = new Dictionary<string, string>(StringComparer.Ordinal);
        var cut = Math.Min(TokenIndex ?? pairs?.Count ?? 0, pairs?.Count ?? 0);
        for (var i = 0; pairs != null && i < cut; i++)
            target[pairs[i].Key] = pairs[i].Value;

        var pattern = TokenTemplate ?? string.Empty;
        foreach (var token in EnumerateTokens(theme))
        {
            var colored = TokenColored ? ShadowColors.DeriveColored(token.Value) : string.Empty;
            var replacement = TokenByValue || TokenFamily == UtilityTokenFamily.Animation
                ? token.Value
                : token.Key;
            // The bare token (empty key) references --radius / --shadow, not --radius-.
            var tokenPattern = token.Key.Length == 0 && replacement.Length == 0 ? pattern.Replace("-{v}", string.Empty) : pattern;
            var declarations = tokenPattern
                .Replace("{colored}", colored)
                .Replace("{tv}", token.Value)
                .Replace("{v}", replacement);
            target[token.Key] = declarations;
        }

        for (var i = cut; pairs != null && i < pairs.Count; i++)
            target[pairs[i].Key] = pairs[i].Value;

        return target;
    }

    private IEnumerable<KeyValuePair<string, string>> EnumerateTokens(Theme theme)
    {
        switch (TokenFamily)
        {
            case UtilityTokenFamily.Radius:
                foreach (var pair in theme.Radius) yield return pair;
                break;
            case UtilityTokenFamily.Shadow:
                foreach (var pair in theme.Shadows) yield return pair;
                break;
            case UtilityTokenFamily.Text:
                foreach (var pair in theme.TextSizes) yield return new(pair.Key, pair.Value.Size);
                break;
            case UtilityTokenFamily.Ease:
                foreach (var pair in theme.Eases) yield return pair;
                break;
            case UtilityTokenFamily.Font:
                foreach (var pair in theme.Fonts) yield return pair;
                break;
            case UtilityTokenFamily.Container:
                foreach (var pair in theme.Containers) yield return pair;
                break;
            case UtilityTokenFamily.Animation:
                foreach (var pair in theme.Animations)
                {
                    if (pair.Key.StartsWith("khamsin-", StringComparison.Ordinal))
                        continue;

                    yield return new(pair.Key, pair.Value.Value);
                }

                break;
        }
    }

    private static Dictionary<string, string>? Copy(IReadOnlyList<KeyValuePair<string, string>>? pairs)
    {
        if (pairs is null || pairs.Count == 0)
            return null;

        var copy = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in pairs) copy[pair.Key] = pair.Value;

        return copy;
    }

    internal int? TokenIndex { get; set; }
}
