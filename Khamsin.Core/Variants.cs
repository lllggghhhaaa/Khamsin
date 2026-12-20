using System.Globalization;

namespace Khamsin;

public enum VariantKind
{
    /// <summary>Adds a pseudo-class or pseudo-element to the utility selector.</summary>
    Pseudo,

    /// <summary>Wraps the rule in a media query.</summary>
    Media,

    /// <summary>Wraps the rule in a supports query.</summary>
    Supports,

    /// <summary>Wraps the rule in an arbitrary at-rule, e.g. <c>@container</c>.</summary>
    AtRule,

    /// <summary>Prepends a selector fragment, e.g. <c>.dark </c> or <c>.group:hover </c>.</summary>
    Prefix,

    /// <summary>Replaces <c>&amp;</c> in an arbitrary selector template.</summary>
    Selector
}

/// <summary>Declarative description of one variant.</summary>
public sealed record VariantDefinition(
    string Name,
    int Weight,
    VariantKind Kind,
    string? Pseudo = null,
    string? Media = null,
    string? SelectorPrefix = null);

/// <summary>
/// The closed set of variants the engine understands, plus the dynamic forms that are still
/// statically readable: arbitrary selectors, arbitrary at-rules, <c>has-</c>, <c>data-</c> and
/// <c>aria-</c> variants. Unknown variants are diagnostics, never silent output.
/// </summary>
public sealed class VariantRegistry
{
    private readonly Dictionary<string, VariantDefinition> _byName;
    private readonly Theme _theme;

    private VariantRegistry(Dictionary<string, VariantDefinition> byName, Theme theme)
    {
        _byName = byName;
        _theme = theme;
    }

    public static VariantRegistry Default => DefaultVariants.Instance;

    public IEnumerable<VariantDefinition> All => _byName.Values;

    public bool TryGet(string name, out VariantDefinition definition) => 
        _byName.TryGetValue(name, out definition!) || TryCreateDynamic(name, out definition!);

    internal static Dictionary<string, VariantDefinition> Build(Theme theme)
    {
        var variants = new List<VariantDefinition>
        {
            // Child and descendant variants: *:p-2 styles direct children, **:p-2 every descendant.
            new("*", 2, VariantKind.Selector, SelectorPrefix: ":is(& > *)"),
            new("**", 2, VariantKind.Selector, SelectorPrefix: ":is(& *)"),

            new("first", 20, VariantKind.Pseudo, Pseudo: ":first-child"),
            new("last", 21, VariantKind.Pseudo, Pseudo: ":last-child"),
            new("only", 21, VariantKind.Pseudo, Pseudo: ":only-child"),
            new("odd", 22, VariantKind.Pseudo, Pseudo: ":nth-child(odd)"),
            new("even", 23, VariantKind.Pseudo, Pseudo: ":nth-child(even)"),
            new("first-of-type", 23, VariantKind.Pseudo, Pseudo: ":first-of-type"),
            new("last-of-type", 23, VariantKind.Pseudo, Pseudo: ":last-of-type"),
            new("only-of-type", 23, VariantKind.Pseudo, Pseudo: ":only-of-type"),

            // Pseudo-elements
            new("first-line", 12, VariantKind.Pseudo, Pseudo: "::first-line"),
            new("first-letter", 12, VariantKind.Pseudo, Pseudo: "::first-letter"),
            new("placeholder", 12, VariantKind.Pseudo, Pseudo: "::placeholder"),
            new("file", 12, VariantKind.Pseudo, Pseudo: "::file-selector-button"),
            // Like Tailwind, marker: and selection: also reach descendants: <ul class="marker:…">.
            new("marker", 12, VariantKind.Selector, SelectorPrefix: ":is(& *, &)::marker"),
            new("selection", 13, VariantKind.Selector, SelectorPrefix: ":is(& *, &)::selection"),
            new("before", 14, VariantKind.Pseudo, Pseudo: "::before"),
            new("after", 14, VariantKind.Pseudo, Pseudo: "::after"),
            new("backdrop", 14, VariantKind.Pseudo, Pseudo: "::backdrop"),
            new("details-content", 12, VariantKind.Pseudo, Pseudo: "::details-content"),

            new("hover", 30, VariantKind.Pseudo, Pseudo: ":hover", Media: "(hover:hover)"),
            new("focus", 40, VariantKind.Pseudo, Pseudo: ":focus"),
            new("focus-visible", 41, VariantKind.Pseudo, Pseudo: ":focus-visible"),
            new("focus-within", 42, VariantKind.Pseudo, Pseudo: ":focus-within"),
            new("active", 43, VariantKind.Pseudo, Pseudo: ":active"),
            new("visited", 44, VariantKind.Pseudo, Pseudo: ":visited"),
            new("target", 44, VariantKind.Pseudo, Pseudo: ":target"),
            new("open", 44, VariantKind.Pseudo, Pseudo: "[open]"),
            new("empty", 44, VariantKind.Pseudo, Pseudo: ":empty"),
            new("read-only", 44, VariantKind.Pseudo, Pseudo: ":read-only"),
            new("read-write", 44, VariantKind.Pseudo, Pseudo: ":read-write"),
            new("placeholder-shown", 44, VariantKind.Pseudo, Pseudo: ":placeholder-shown"),
            new("autofill", 44, VariantKind.Pseudo, Pseudo: ":is(:autofill,:-webkit-autofill)"),
            new("invalid", 44, VariantKind.Pseudo, Pseudo: ":invalid"),
            new("valid", 44, VariantKind.Pseudo, Pseudo: ":valid"),
            new("user-invalid", 44, VariantKind.Pseudo, Pseudo: ":user-invalid"),
            new("user-valid", 44, VariantKind.Pseudo, Pseudo: ":user-valid"),
            new("required", 44, VariantKind.Pseudo, Pseudo: ":required"),
            new("optional", 44, VariantKind.Pseudo, Pseudo: ":optional"),
            new("in-range", 44, VariantKind.Pseudo, Pseudo: ":in-range"),
            new("out-of-range", 44, VariantKind.Pseudo, Pseudo: ":out-of-range"),
            new("indeterminate", 44, VariantKind.Pseudo, Pseudo: ":indeterminate"),
            new("default", 44, VariantKind.Pseudo, Pseudo: ":default"),
            new("checked", 45, VariantKind.Pseudo, Pseudo: ":checked"),
            new("enabled", 46, VariantKind.Pseudo, Pseudo: ":enabled"),
            new("disabled", 47, VariantKind.Pseudo, Pseudo: ":disabled"),
            new("inert", 44, VariantKind.Pseudo, Pseudo: ":is([inert],[inert] *)"),
            new("rtl", 9, VariantKind.Prefix, SelectorPrefix: "[dir=\"rtl\"] "),
            new("ltr", 9, VariantKind.Prefix, SelectorPrefix: "[dir=\"ltr\"] "),

            new("group-hover", 10, VariantKind.Prefix, SelectorPrefix: ".group:hover ", Media: "(hover:hover)"),
            new("group-open", 10, VariantKind.Prefix, SelectorPrefix: ".group[open] "),
            new("group-focus", 11, VariantKind.Prefix, SelectorPrefix: ".group:focus "),
            new("group-focus-visible", 11, VariantKind.Prefix, SelectorPrefix: ".group:focus-visible "),
            new("group-focus-within", 11, VariantKind.Prefix, SelectorPrefix: ".group:focus-within "),
            new("group-active", 11, VariantKind.Prefix, SelectorPrefix: ".group:active "),
            new("peer-hover", 15, VariantKind.Prefix, SelectorPrefix: ".peer:hover ~ ", Media: "(hover:hover)"),
            new("peer-focus", 16, VariantKind.Prefix, SelectorPrefix: ".peer:focus ~ "),
            new("peer-focus-visible", 16, VariantKind.Prefix, SelectorPrefix: ".peer:focus-visible ~ "),
            new("peer-focus-within", 16, VariantKind.Prefix, SelectorPrefix: ".peer:focus-within ~ "),
            new("peer-checked", 17, VariantKind.Prefix, SelectorPrefix: ".peer:checked ~ "),
            new("peer-disabled", 17, VariantKind.Prefix, SelectorPrefix: ".peer:disabled ~ "),
            new("peer-first", 17, VariantKind.Prefix, SelectorPrefix: ".peer:first-child ~ "),
            new("peer-last", 17, VariantKind.Prefix, SelectorPrefix: ".peer:last-child ~ "),
            new("peer-odd", 17, VariantKind.Prefix, SelectorPrefix: ".peer:nth-child(odd) ~ "),
            new("peer-even", 17, VariantKind.Prefix, SelectorPrefix: ".peer:nth-child(even) ~ "),

            // Media states that do not depend on the theme
            new("print", 5, VariantKind.Media, Media: "print"),
            new("motion-safe", 6, VariantKind.Media, Media: "(prefers-reduced-motion: no-preference)"),
            new("motion-reduce", 6, VariantKind.Media, Media: "(prefers-reduced-motion: reduce)"),
            new("contrast-more", 6, VariantKind.Media, Media: "(prefers-contrast: more)"),
            new("contrast-less", 6, VariantKind.Media, Media: "(prefers-contrast: less)"),
            new("portrait", 6, VariantKind.Media, Media: "(orientation: portrait)"),
            new("landscape", 6, VariantKind.Media, Media: "(orientation: landscape)"),
            new("forced-colors", 6, VariantKind.Media, Media: "(forced-colors: active)"),
            new("pointer-fine", 6, VariantKind.Media, Media: "(pointer: fine)"),
            new("pointer-coarse", 6, VariantKind.Media, Media: "(pointer: coarse)"),
            new("any-pointer-fine", 6, VariantKind.Media, Media: "(any-pointer: fine)"),
            new("any-pointer-coarse", 6, VariantKind.Media, Media: "(any-pointer: coarse)"),
            new("pointer-none", 6, VariantKind.Media, Media: "(pointer: none)"),
            new("any-pointer-none", 6, VariantKind.Media, Media: "(any-pointer: none)"),
            new("noscript", 6, VariantKind.Media, Media: "(scripting: none)"),
            new("inverted-colors", 6, VariantKind.Media, Media: "(inverted-colors: inverted)"),
            new("starting", 8, VariantKind.AtRule, Media: "@starting-style"),
        };

        var map = new Dictionary<string, VariantDefinition>(StringComparer.Ordinal);
        foreach (var variant in variants) map.Add(variant.Name, variant);

        // Dark strategy: the configured selector prefix by default, or the v4 media query when the
        // configuration sets dark to the sentinel "media". Dark sorts after every breakpoint.
        map.Add("dark",
            string.Equals(theme.DarkSelector, "media", StringComparison.Ordinal)
                ? new VariantDefinition("dark", 200, VariantKind.Media, Media: "(prefers-color-scheme: dark)")
                : new VariantDefinition("dark", 200, VariantKind.Prefix, SelectorPrefix: $"{theme.DarkSelector} "));

        // Breakpoints cascade above every state variant (Tailwind order): responsive rules come
        // last so `hover:bg-a md:bg-b` and `dark:hidden md:flex` resolve to the md class at md+.
        // `max-*` rules precede `min-*` rules, which precede the named breakpoints.
        var breakpointWeight = 90;
        foreach (var breakpoint in OrderedBreakpoints(theme))
        {
            map.Add(breakpoint.Key, new VariantDefinition(breakpoint.Key, breakpointWeight, VariantKind.Media, Media: $"(min-width:{breakpoint.Value})"));
            map.Add($"max-{breakpoint.Key}", new VariantDefinition($"max-{breakpoint.Key}", 70, VariantKind.Media, Media: $"not all and (min-width:{breakpoint.Value})"));
            breakpointWeight += 10;
        }

        return map;
    }

    /// <summary>
    /// Breakpoints in ascending width order so cascade weights match viewport size. Unparsable
    /// units sort after the known ones, alphabetically, but still become usable variants.
    /// </summary>
    internal static List<KeyValuePair<string, string>> OrderedBreakpoints(Theme theme)
    {
        var known = new List<(KeyValuePair<string, string> Entry, double Width)>();
        var unknown = new List<KeyValuePair<string, string>>();
        foreach (var entry in theme.Breakpoints)
        {
            if (TryParseWidth(entry.Value, out var width)) known.Add((entry, width));
            else unknown.Add(entry);
        }

        known.Sort(static (left, right) =>
        {
            var byWidth = left.Width.CompareTo(right.Width);
            return byWidth != 0 ? byWidth : string.CompareOrdinal(left.Entry.Key, right.Entry.Key);
        });
        unknown.Sort(static (left, right) => string.CompareOrdinal(left.Key, right.Key));

        var ordered = new List<KeyValuePair<string, string>>(known.Count + unknown.Count);
        foreach (var (entry, _) in known) ordered.Add(entry);
        ordered.AddRange(unknown);
        return ordered;
    }

    private static bool TryParseWidth(string value, out double width)
    {
        width = 0;
        string numberPart;
        double factor;
        if (value.EndsWith("rem", StringComparison.Ordinal))
        {
            numberPart = value.Substring(0, value.Length - 3);
            factor = 16;
        }
        else if (value.EndsWith("em", StringComparison.Ordinal))
        {
            numberPart = value.Substring(0, value.Length - 2);
            factor = 16;
        }
        else if (value.EndsWith("px", StringComparison.Ordinal))
        {
            numberPart = value.Substring(0, value.Length - 2);
            factor = 1;
        }
        else
        {
            return false;
        }

        if (numberPart.Length == 0 || !double.TryParse(numberPart, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
            return false;

        width = number * factor;
        return true;
    }

    internal static VariantRegistry Create(Theme theme) => new(Build(theme), theme);

    /// <summary>States available to named group and peer variants, e.g. <c>group-hover/card:</c>.</summary>
    private static readonly Dictionary<string, string> NamedStates = new(StringComparer.Ordinal)
    {
        ["hover"] = ":hover",
        ["focus"] = ":focus",
        ["focus-visible"] = ":focus-visible",
        ["focus-within"] = ":focus-within",
        ["active"] = ":active",
        ["disabled"] = ":disabled",
        ["checked"] = ":checked",
        ["first"] = ":first-child",
        ["last"] = ":last-child",
        ["odd"] = ":nth-child(odd)",
        ["even"] = ":nth-child(even)",
        ["open"] = "[open]",
    };

    /// <summary>
    /// Recognises variants whose selector cannot be listed up front but is still a literal:
    /// <c>[&amp;&gt;li]</c>, <c>[@supports(display:grid)]</c>, <c>has-[:checked]</c>,
    /// <c>data-[state=open]</c>, <c>aria-[sort=ascending]</c>, their group/peer forms and named
    /// group/peer states such as <c>group-hover/card</c>.
    /// </summary>
    private bool TryCreateDynamic(string name, out VariantDefinition definition)
    {
        definition = null!;

        if (TryCreateNamed(name, out definition))
            return true;

        if (TryCreateContainerQuery(name, out definition))
            return true;

        if (TryCreateNegation(name, out definition))
            return true;

        if (TryCreateNth(name, out definition))
            return true;

        if (name.Length > 2 && name[0] == '[' && name[name.Length - 1] == ']')
        {
            var inner = ArbitraryValue.Decode(name.Substring(1, name.Length - 2).Trim());
            if (!IsSafeFragment(inner))
                return false;

            if (inner[0] == '@')
            {
                if (!IsSupportedAtRule(inner))
                    return false;

                definition = new VariantDefinition(name, 400, VariantKind.AtRule, Media: inner);
                return true;
            }

            // Tailwind wraps selectors that do not mention the current element in :is(),
            // appends relative selectors and substitutes & everywhere else.
            string selector;
            if (inner.IndexOf('&') >= 0)
                selector = inner;
            else if (inner[0] is '>' or '+' or '~')
                selector = "&" + inner;
            else
                selector = $"&:is({inner})";

            definition = new VariantDefinition(name, 400, VariantKind.Selector, SelectorPrefix: selector);
            return true;
        }

        if (TryBracket(name, "has-[", out var has))
        {
            definition = new VariantDefinition(name, 55, VariantKind.Pseudo, Pseudo: $":has({has})");
            return true;
        }

        // has-checked: matches when any descendant is in that state.
        if (name.StartsWith("has-", StringComparison.Ordinal) && !name.StartsWith("has-has-", StringComparison.Ordinal) &&
            TryGetSelectorState(name.Substring(4), out var hasState, out var hasMedia))
        {
            definition = new VariantDefinition(name, 55, VariantKind.Pseudo, Pseudo: $":has(*{hasState})", Media: hasMedia);
            return true;
        }

        if (TryCreateAncestor(name, out definition))
            return true;

        if (TryBracket(name, "data-[", out var data))
        {
            definition = new VariantDefinition(name, 55, VariantKind.Pseudo, Pseudo: $"[data-{data}]");
            return true;
        }

        if (TryBracket(name, "aria-[", out var aria))
        {
            definition = new VariantDefinition(name, 55, VariantKind.Pseudo, Pseudo: $"[aria-{aria}]");
            return true;
        }

        if (TryBracket(name, "group-has-[", out var groupHas))
        {
            definition = new VariantDefinition(name, 10, VariantKind.Prefix, SelectorPrefix: $".group:has({groupHas}) ");
            return true;
        }

        if (TryBracket(name, "group-data-[", out var groupData))
        {
            definition = new VariantDefinition(name, 10, VariantKind.Prefix, SelectorPrefix: $".group[data-{groupData}] ");
            return true;
        }

        if (TryBracket(name, "group-aria-[", out var groupAria))
        {
            definition = new VariantDefinition(name, 10, VariantKind.Prefix, SelectorPrefix: $".group[aria-{groupAria}] ");
            return true;
        }

        if (TryBracket(name, "peer-has-[", out var peerHas))
        {
            definition = new VariantDefinition(name, 15, VariantKind.Prefix, SelectorPrefix: $".peer:has({peerHas}) ~ ");
            return true;
        }

        if (TryBracket(name, "peer-data-[", out var peerData))
        {
            definition = new VariantDefinition(name, 15, VariantKind.Prefix, SelectorPrefix: $".peer[data-{peerData}] ~ ");
            return true;
        }

        if (TryBracket(name, "peer-aria-[", out var peerAria))
        {
            definition = new VariantDefinition(name, 15, VariantKind.Prefix, SelectorPrefix: $".peer[aria-{peerAria}] ~ ");
            return true;
        }

        if (TryCreateAttributeShorthand(name, out definition))
            return true;

        if (TryCreateShorthandAtRule(name, out definition))
            return true;

        if (TryCreateRelational(name, null, isNamed: false, out definition))
            return true;

        return false;
    }

    /// <summary>
    /// <c>in-focus:</c> and <c>in-[.dark]:</c>: matches when any ancestor is in that state or
    /// matches that selector, without needing a group marker.
    /// </summary>
    private bool TryCreateAncestor(string name, out VariantDefinition definition)
    {
        definition = null!;
        if (!name.StartsWith("in-", StringComparison.Ordinal))
            return false;

        var rest = name.Substring(3);
        if (rest.Length > 2 && rest[0] == '[' && rest[rest.Length - 1] == ']')
        {
            var inner = ArbitraryValue.Decode(rest.Substring(1, rest.Length - 2).Trim());
            if (!IsSafeFragment(inner))
                return false;

            definition = inner.IndexOf('&') >= 0
                ? new VariantDefinition(name, 12, VariantKind.Selector, SelectorPrefix: inner)
                : new VariantDefinition(name, 12, VariantKind.Prefix, SelectorPrefix: $":where({inner}) ");
            return true;
        }

        if (rest.StartsWith("in-", StringComparison.Ordinal) || !TryGetSelectorState(rest, out var pseudo, out var media))
            return false;

        definition = new VariantDefinition(name, 12, VariantKind.Prefix, SelectorPrefix: $":where(*{pseudo}) ", Media: media);
        return true;
    }

    /// <summary>
    /// Container query variants: <c>@sm</c>, <c>@max-md</c> and their named forms
    /// (<c>@sm/card</c>) resolve against the theme's container tokens and wrap in
    /// <c>@container (min-width/max-width: …)</c>.
    /// </summary>
    private bool TryCreateContainerQuery(string name, out VariantDefinition definition)
    {
        definition = null!;
        if (name.Length < 2 || name[0] != '@')
            return false;

        var rest = name.Substring(1);
        string? label = null;
        var slash = CssSyntax.IndexOfTopLevel(rest, '/');
        if (slash >= 0)
        {
            label = rest.Substring(slash + 1);
            rest = rest.Substring(0, slash);
            if (!UtilityEntry.IsValidUtilityLabel(label))
                return false;
        }

        string comparison;
        string width;
        if (rest.StartsWith("[", StringComparison.Ordinal) && rest.EndsWith("]", StringComparison.Ordinal) && rest.Length > 2)
        {
            width = ArbitraryValue.Decode(rest.Substring(1, rest.Length - 2).Trim());
            if (!IsSafeFragment(width))
                return false;

            comparison = "min-width";
        }
        else if (rest.StartsWith("min-[", StringComparison.Ordinal) && rest.EndsWith("]", StringComparison.Ordinal))
        {
            width = rest.Substring(5, rest.Length - 6).Trim();
            if (!IsSafeFragment(width))
                return false;

            comparison = "min-width";
        }
        else if (rest.StartsWith("max-[", StringComparison.Ordinal) && rest.EndsWith("]", StringComparison.Ordinal))
        {
            width = rest.Substring(5, rest.Length - 6).Trim();
            if (!IsSafeFragment(width))
                return false;

            comparison = "max-width";
        }
        else
        {
            var isMax = rest.StartsWith("max-", StringComparison.Ordinal);
            var isMin = !isMax && rest.StartsWith("min-", StringComparison.Ordinal) && !_theme.Containers.ContainsKey(rest);
            var sizeName = isMax || isMin ? rest.Substring(4) : rest;
            if (!UtilityEntry.IsValidUtilityLabel(sizeName))
                return false;

            if (!_theme.Containers.TryGetValue(sizeName, out var tokenWidth))
                return false;

            width = tokenWidth;
            comparison = isMax ? "max-width" : "min-width";
        }
        var container = label is null ? string.Empty : $" {label}";

        // Container queries cascade above viewport breakpoints (Tailwind v4 order).
        definition = new VariantDefinition(name, 300, VariantKind.AtRule, Media: $"@container{container} ({comparison}:{width})");
        return true;
    }

    /// <summary>
    /// The v4 negation variant: <c>not-hover:</c>, structural states such as <c>not-first:</c>,
    /// and arbitrary payloads (<c>not-[data-open]</c>) compile to <c>:not(…)</c>.
    /// </summary>
    private bool TryCreateNegation(string name, out VariantDefinition definition)
    {
        definition = null!;
        if (!name.StartsWith("not-", StringComparison.Ordinal))
            return false;

        var rest = name.Substring(4);
        if (rest.Length > 2 && rest[0] == '[' && rest[rest.Length - 1] == ']')
        {
            var inner = ArbitraryValue.Decode(rest.Substring(1, rest.Length - 2).Trim());
            if (!IsSafeFragment(inner))
                return false;

            // A bare attribute name implies its presence selector; anything else is inserted
            // verbatim as the :not() argument.
            var argument = IsAttributeName(inner) ? $"[{inner}]" : inner;
            definition = new VariantDefinition(name, 1, VariantKind.Pseudo, Pseudo: $":not({argument})");
            return true;
        }

        if (NamedStates.TryGetValue(rest, out var state))
        {
            definition = new VariantDefinition(name, 1, VariantKind.Pseudo, Pseudo: $":not({state})");
            return true;
        }

        // Any other state that only appends a pseudo-class or attribute test negates the same way:
        // not-placeholder-shown, not-data-open, not-aria-expanded, not-nth-3.
        if (rest.StartsWith("not-", StringComparison.Ordinal))
            return false;

        if (TryGetSelectorState(rest, out var pseudo, out _))
        {
            definition = new VariantDefinition(name, 1, VariantKind.Pseudo, Pseudo: $":not({pseudo})");
            return true;
        }

        // Wrappers negate their condition: not-md, not-dark, not-print, not-supports-[…], not-@md.
        if (!TryGet(rest, out var wrapped))
            return false;

        switch (wrapped.Kind)
        {
            case VariantKind.Media when wrapped.Media is not null:
                definition = new VariantDefinition(name, wrapped.Weight, VariantKind.Media, Media: NegateMedia(wrapped.Media));
                return true;

            case VariantKind.AtRule when wrapped.Media is not null && TryNegateAtRule(wrapped.Media, out var negated):
                definition = new VariantDefinition(name, wrapped.Weight, VariantKind.AtRule, Media: negated);
                return true;

            case VariantKind.Prefix when wrapped.SelectorPrefix is { Length: > 0 } prefix:
                // dark (class strategy), group-* and peer-* match through an ancestor or sibling:
                // the negation excludes elements that have one. A media guard (group-hover's
                // hover:hover) is dropped, as for not-hover.
                definition = new VariantDefinition(name, 1, VariantKind.Pseudo, Pseudo: $":not({prefix}*)");
                return true;
        }

        return false;
    }

    /// <summary><c>(min-width:48rem)</c> → <c>not all and (min-width:48rem)</c>, and back.</summary>
    private static string NegateMedia(string media)
    {
        const string negation = "not all and ";
        if (media.StartsWith(negation, StringComparison.Ordinal))
            return media.Substring(negation.Length);

        return media.StartsWith("(", StringComparison.Ordinal) ? negation + media : "not " + media;
    }

    private static bool TryNegateAtRule(string rule, out string negated)
    {
        negated = string.Empty;
        foreach (var keyword in new[] { "@media ", "@supports", "@container" })
        {
            if (!rule.StartsWith(keyword, StringComparison.Ordinal))
                continue;

            var condition = rule.Substring(keyword.Length).Trim();
            if (keyword == "@media ")
            {
                negated = "@media " + NegateMedia(condition);
                return true;
            }

            // @container name (min-width:…) keeps its name in front of the negated query.
            var name = string.Empty;
            var open = condition.IndexOf('(');
            if (open < 0)
                return false;

            if (open > 0)
            {
                name = condition.Substring(0, open).Trim() + " ";
                condition = condition.Substring(open);
            }

            if (condition.StartsWith("not ", StringComparison.Ordinal))
                return false;

            negated = $"{keyword.TrimEnd()} {name}not {condition}";
            return true;
        }

        return false;
    }

    /// <summary>
    /// Resolves a variant that only appends a pseudo-class or attribute test to the element
    /// (hover, disabled, data-open, aria-expanded, has-[…], nth-3, not-hover, …). Pseudo-elements,
    /// wrappers and prefix variants are rejected: they cannot be moved onto a group or peer marker.
    /// </summary>
    private bool TryGetSelectorState(string state, out string pseudo, out string? media)
    {
        pseudo = string.Empty;
        media = null;
        if (state.Length == 0 || !TryGet(state, out var definition))
            return false;

        if (definition.Kind != VariantKind.Pseudo || string.IsNullOrEmpty(definition.Pseudo) ||
            definition.Pseudo!.StartsWith("::", StringComparison.Ordinal))
            return false;

        pseudo = definition.Pseudo;
        media = definition.Media;
        return true;
    }

    /// <summary>
    /// Group and peer variants for any selector state: <c>group-disabled:</c>,
    /// <c>peer-placeholder-shown:</c>, <c>group-aria-expanded:</c>, <c>peer-data-open:</c>,
    /// <c>group-not-hover:</c>, arbitrary <c>group-[.is-open]:</c> / <c>peer-[&amp;:nth-child(2)]:</c>,
    /// and, with a label, their named forms (<c>group-disabled/card:</c>).
    /// </summary>
    private bool TryCreateRelational(string name, string? label, bool isNamed, out VariantDefinition definition)
    {
        definition = null!;
        var kind = isNamed ? name.Substring(0, name.LastIndexOf('/')) : name;
        var isPeer = kind.StartsWith("peer-", StringComparison.Ordinal);
        var isGroup = kind.StartsWith("group-", StringComparison.Ordinal);
        if (!isPeer && !isGroup)
            return false;

        var state = kind.Substring(isPeer ? "peer-".Length : "group-".Length);
        var marker = (isPeer ? ".peer" : ".group") + (label is null ? string.Empty : $"\\/{label}");

        string selector;
        string? media = null;
        if (state.Length > 2 && state[0] == '[' && state[state.Length - 1] == ']')
        {
            var inner = ArbitraryValue.Decode(state.Substring(1, state.Length - 2).Trim());
            if (!IsSafeFragment(inner))
                return false;

            // & stands for the marker element; a bare selector must also match it.
            selector = inner.IndexOf('&') >= 0 ? inner.Replace("&", marker) : $"{marker}:is({inner})";
        }
        else
        {
            if (!TryGetSelectorState(state, out var pseudo, out media))
                return false;

            selector = marker + pseudo;
        }

        definition = new VariantDefinition(
            name,
            isPeer ? (isNamed ? 15 : 17) : (isNamed ? 10 : 11),
            VariantKind.Prefix,
            SelectorPrefix: selector + (isPeer ? " ~ " : " "),
            Media: media);
        return true;
    }

    private static readonly (string Prefix, string Pseudo)[] NthForms =
    [
        ("nth-last-of-type-", "nth-last-of-type"),
        ("nth-of-type-", "nth-of-type"),
        ("nth-last-", "nth-last-child"),
        ("nth-", "nth-child"),
    ];

    /// <summary>v4.1 positional variants: <c>nth-3:</c>, <c>nth-last-2:</c>, <c>nth-of-type-2:</c>, <c>nth-odd:</c> and arbitrary <c>nth-[2n+1]:</c>.</summary>
    private static bool TryCreateNth(string name, out VariantDefinition definition)
    {
        definition = null!;
        string? kind = null;
        var rest = string.Empty;
        foreach (var (prefix, pseudo) in NthForms)
        {
            if (!name.StartsWith(prefix, StringComparison.Ordinal))
                continue;

            kind = pseudo;
            rest = name.Substring(prefix.Length);
            break;
        }

        if (kind is null)
            return false;

        if (rest.Length > 2 && rest[0] == '[' && rest[rest.Length - 1] == ']')
        {
            var formula = ArbitraryValue.Decode(rest.Substring(1, rest.Length - 2).Trim());
            if (!IsSafeFragment(formula))
                return false;

            definition = new VariantDefinition(name, 24, VariantKind.Pseudo, Pseudo: $":{kind}({formula})");
            return true;
        }

        var valid = rest == "odd" || rest == "even" || (rest.Length is > 0 and <= 4 && rest.All(char.IsDigit));
        if (!valid)
            return false;

        definition = new VariantDefinition(name, 24, VariantKind.Pseudo, Pseudo: $":{kind}({rest})");
        return true;
    }

    /// <summary>v4 attribute shorthands: <c>data-open:</c> and the named <c>aria-busy:</c>-style set.</summary>
    private static bool TryCreateAttributeShorthand(string name, out VariantDefinition definition)
    {
        definition = null!;

        if (name.StartsWith("data-", StringComparison.Ordinal) && name.IndexOf('[') < 0)
        {
            var label = name.Substring("data-".Length);
            if (UtilityEntry.IsValidUtilityLabel(label))
            {
                definition = new VariantDefinition(name, 55, VariantKind.Pseudo, Pseudo: $"[data-{label}]");
                return true;
            }

            return false;
        }

        if (name.StartsWith("aria-", StringComparison.Ordinal) && name.IndexOf('[') < 0 && AriaNamed.TryGetValue(name, out var value))
        {
            definition = new VariantDefinition(name, 55, VariantKind.Pseudo, Pseudo: $"[aria-{name.Substring("aria-".Length)}=\"{value}\"]");
            return true;
        }

        return false;
    }

    private static bool IsAttributeName(string candidate)
    {
        if (candidate.Length == 0)
            return false;

        foreach (var c in candidate)
            if (c is not (>= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '-' or '_'))
                return false;

        return true;
    }

    /// <summary>Named v4 aria states with their fixed values.</summary>
    private static readonly Dictionary<string, string> AriaNamed = new(StringComparer.Ordinal)
    {
        ["aria-busy"] = "true",
        ["aria-checked"] = "true",
        ["aria-disabled"] = "true",
        ["aria-expanded"] = "true",
        ["aria-hidden"] = "true",
        ["aria-pressed"] = "true",
        ["aria-readonly"] = "true",
        ["aria-required"] = "true",
        ["aria-selected"] = "true",
        ["aria-sort"] = "ascending",
    };

    /// <summary>Shorthand wrappers: <c>supports-[display:grid]:</c> and arbitrary <c>min-[600px]:</c>/<c>max-[600px]:</c> breakpoints.</summary>
    private static bool TryCreateShorthandAtRule(string name, out VariantDefinition definition)
    {
        definition = null!;

        if (name.StartsWith("supports-[", StringComparison.Ordinal) && name.EndsWith("]", StringComparison.Ordinal))
        {
            var inner = name.Substring("supports-[".Length, name.Length - "supports-[".Length - 1).Trim();
            if (IsSafeFragment(inner))
            {
                definition = new VariantDefinition(name, 58, VariantKind.AtRule, Media: $"@supports({inner})");
                return true;
            }

            return false;
        }

        // supports-grid: a bare property name checks that the property is supported.
        if (name.StartsWith("supports-", StringComparison.Ordinal) && IsAttributeName(name.Substring("supports-".Length)))
        {
            definition = new VariantDefinition(name, 58, VariantKind.AtRule, Media: $"@supports({name.Substring("supports-".Length)}:var(--tw))");
            return true;
        }

        foreach (var (prefix, comparison, weight) in new[] { ("min-[", "min-width", 80), ("max-[", "min-width", 60) })
        {
            if (!name.StartsWith(prefix, StringComparison.Ordinal) || !name.EndsWith("]", StringComparison.Ordinal))
                continue;

            var inner = name.Substring(prefix.Length, name.Length - prefix.Length - 1).Trim();
            if (!IsSafeFragment(inner))
                return false;

            var media = prefix == "max-["
                ? $"@media not all and ({comparison}:{inner})"
                : $"@media ({comparison}:{inner})";
            definition = new VariantDefinition(name, weight, VariantKind.AtRule, Media: media);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Named group and peer variants: <c>group-hover/card</c> targets
    /// <c>.group\/card:hover</c> descendants, <c>peer-focus/dialog</c> targets
    /// <c>.peer\/dialog:focus ~</c> siblings. The sentinel class <c>group/name</c> needs no CSS.
    /// </summary>
    private bool TryCreateNamed(string name, out VariantDefinition definition)
    {
        definition = null!;

        var slash = name.LastIndexOf('/');
        if (slash <= 0 || slash == name.Length - 1)
            return false;

        var label = name.Substring(slash + 1);
        if (!IsValidLabel(label))
            return false;

        return TryCreateRelational(name, label, isNamed: true, out definition);
    }

    private static bool IsValidLabel(string label)
    {
        if (label.Length is 0 or > 64)
            return false;

        foreach (var c in label)
            if (c is not (>= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '-' or '_'))
                return false;

        return true;
    }

    private static bool TryBracket(string name, string prefix, out string inner)
    {
        inner = string.Empty;
        if (name.Length <= prefix.Length + 1 || !name.StartsWith(prefix, StringComparison.Ordinal) || name[name.Length - 1] != ']')
            return false;

        inner = ArbitraryValue.Decode(name.Substring(prefix.Length, name.Length - prefix.Length - 1).Trim());
        return IsSafeFragment(inner);
    }

    private static bool IsSupportedAtRule(string prelude)
    {
        if (!(prelude.StartsWith("@media", StringComparison.Ordinal) ||
              prelude.StartsWith("@supports", StringComparison.Ordinal) ||
              prelude.StartsWith("@container", StringComparison.Ordinal)))
            return false;

        return IsSafeFragment(prelude);
    }

    internal static bool IsSafeFragment(string fragment) => CssSyntax.IsSafeFragment(fragment);

    private static class DefaultVariants
    {
        internal static readonly VariantRegistry Instance = Create(Theme.Default);
    }
}
