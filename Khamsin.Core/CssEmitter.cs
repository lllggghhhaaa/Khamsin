using System.Numerics;
using System.Text;

namespace Khamsin;

/// <summary>
/// Emits deterministic CSS for a set of parsed classes. Ordering is layer, variant bitmask,
/// property order, then class name; identical input always produces identical bytes. Output is
/// minified by default and can be written in an indented form for debugging.
/// </summary>
public static class CssEmitter
{
    /// <summary>
    /// Emits deterministic CSS for a set of parsed classes.
    /// </summary>
    /// <param name="classes">The parsed utilities to emit.</param>
    /// <param name="theme">The theme supplying tokens and breakpoints.</param>
    /// <param name="includeTheme">Emit the <c>theme</c> layer, Preflight and property registrations.</param>
    /// <param name="minify">Emit minified CSS; pass <c>false</c> for an indented form.</param>
    /// <param name="customCss">Authored CSS appended unchanged after the utility layer.</param>
    /// <param name="includePreflight">
    /// Emit Tailwind v4-compatible Preflight. Pass <c>false</c> when the host application already
    /// ships its own reset and you want to avoid duplicate global rules.
    /// </param>
    /// <param name="entries">
    /// The utility table the classes were parsed against, used to register the internal
    /// <c>--khamsin-*</c> variables. Pass the registry's entries so custom utilities register
    /// theirs; defaults to the built-in table.
    /// </param>
    public static string Emit(IEnumerable<ParsedClass> classes, Theme theme, bool includeTheme = true, bool minify = true, string customCss = "", bool includePreflight = true, IReadOnlyList<UtilityEntry>? entries = null)
    {
        if (classes is null)
            throw new ArgumentNullException(nameof(classes));

        if (theme is null)
            throw new ArgumentNullException(nameof(theme));

        var rules = BuildRules(classes, theme);
        rules.Sort(CompareRules);
        rules = MergeAdjacent(rules);
        var animations = UsedAnimations(classes, theme);

        var builder = new StringBuilder(minify ? 4096 : 8192);
        var properties = includeTheme ? InternalProperties(theme, entries) : [];
        if (minify)
            EmitMinified(builder, rules, theme, includeTheme, properties, includePreflight);
        else
            EmitReadable(builder, rules, theme, includeTheme, properties, includePreflight);

        AppendCustomCss(builder, customCss, minify);
        AppendKeyframes(builder, animations, theme, minify);
        return builder.ToString();
    }

    /// <summary>
    /// Appends custom CSS exactly as authored. A top-level <c>@layer theme/base/components/utilities</c>
    /// block keeps its layer; unlayered rules stay unlayered (and therefore outrank the utility
    /// layer), matching CSS cascade rules. Nothing is forced into <c>base</c>.
    /// </summary>
    private static void AppendCustomCss(StringBuilder builder, string customCss, bool minify)
    {
        if (string.IsNullOrWhiteSpace(customCss))
            return;

        if (minify)
        {
            builder.Append(customCss.Trim());
            return;
        }

        builder.Append('\n').Append(customCss.Trim()).Append('\n');
    }

    /// <summary>
    /// Animation names referenced by the emitted classes: theme animations by value, and the
    /// reserved enter/exit keyframes through animate-in/animate-out.
    /// </summary>
    private static List<string> UsedAnimations(IEnumerable<ParsedClass> classes, Theme theme)
    {
        var names = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var parsed in classes)
        {
            if (!string.Equals(parsed.Entry.Group, "animation", StringComparison.Ordinal))
                continue;

            var name = parsed.Entry.Prefix switch
            {
                "animate-in" => "khamsin-enter",
                "animate-out" => "khamsin-exit",
                _ => parsed.Value ?? string.Empty,
            };

            if (name.Length > 0 && theme.Animations.ContainsKey(name) && seen.Add(name))
                names.Add(name);
        }

        names.Sort(StringComparer.Ordinal);
        return names;
    }

    private static void AppendKeyframes(StringBuilder builder, List<string> names, Theme theme, bool minify)
    {
        foreach (var name in names)
        {
            var animation = theme.Animations[name];
            if (animation.Keyframes.Count == 0)
                continue;

            if (minify)
            {
                builder.Append("@keyframes ").Append(name).Append('{');
                foreach (var frame in animation.Keyframes)
                    builder.Append(frame.Key).Append('{').Append(frame.Value).Append('}');

                builder.Append('}');
                continue;
            }

            builder.Append("\n@keyframes ").Append(name).Append(" {\n");
            foreach (var frame in animation.Keyframes)
            {
                builder.Append("  ").Append(frame.Key).Append(" {\n");
                foreach (var declaration in frame.Value.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                    builder.Append("    ").Append(declaration.Trim()).Append(";\n");

                builder.Append("  }\n");
            }

            builder.Append("}\n");
        }
    }

    private static void EmitMinified(
        StringBuilder builder, List<CssRule> rules, Theme theme, bool includeTheme, List<string> properties, bool includePreflight)
    {
        if (includeTheme)
        {
            builder.Append("@layer theme,base,components,utilities;");
            builder.Append("@layer theme{:root{");
            var variables = theme.CssVariables;
            for (var i = 0; i < variables.Count; i++)
            {
                if (i > 0) builder.Append(';');

                builder.Append(variables[i].Key).Append(':').Append(variables[i].Value);
            }

            builder.Append("}}");
            if (includePreflight) AppendPreflightMinified(builder);
            foreach (var property in properties)
                builder.Append("@property ").Append(property).Append("{syntax:\"*\";inherits:false}");
        }

        builder.Append("@layer utilities{");
        WriteRules(builder, rules, minify: true);
        builder.Append('}');
    }

    private static void EmitReadable(
        StringBuilder builder, List<CssRule> rules, Theme theme, bool includeTheme, List<string> properties, bool includePreflight)
    {
        if (includeTheme)
        {
            builder.Append("@layer theme, base, components, utilities;\n\n");
            builder.Append("@layer theme {\n");
            builder.Append("  :root {\n");
            var variables = theme.CssVariables;
            foreach (var variable in variables) 
                builder.Append("    ").Append(variable.Key).Append(": ").Append(variable.Value).Append(";\n");

            builder.Append("  }\n");
            builder.Append("}\n\n");
            if (includePreflight) AppendPreflightReadable(builder);
            AppendPropertiesReadable(builder, properties);
        }

        builder.Append("@layer utilities {\n");
        WriteReadableRules(builder, rules);
        builder.Append('}');
    }

    /// <summary>
    /// Registers Khamsin's internal composition variables as non-inheriting. Without this, a
    /// translate/filter/mask variable set on a parent leaks into every child that reads the same
    /// name; <c>var(..., fallback)</c> only helps when the property was never set anywhere.
    /// </summary>
    private static void AppendPropertiesReadable(StringBuilder builder, List<string> properties)
    {
        foreach (var property in properties)
        {
            builder.Append("@property ").Append(property).Append(" {\n");
            builder.Append("  syntax: \"*\";\n");
            builder.Append("  inherits: false;\n");
            builder.Append("}\n\n");
        }
    }

    /// <summary>
    /// Collects the internal <c>--khamsin-</c> variables from the utility table (built-ins plus
    /// any custom entries the caller parsed against) and the theme's animation keyframes, so the
    /// registered set never drifts from emitted CSS.
    /// </summary>
    private static List<string> InternalProperties(Theme theme, IReadOnlyList<UtilityEntry>? entries)
    {
        var names = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var entry in entries ?? BuiltInTable.Create(theme))
        {
            CollectVariableNames(entry.Template, names);
            CollectVariableNames(entry.ArbitraryTemplate, names);
            if (entry.Values is not null)
                foreach (var value in entry.Values.Values)
                    CollectVariableNames(value, names);

            if (entry.Keywords is not null)
                foreach (var value in entry.Keywords.Values)
                    CollectVariableNames(value, names);
        }

        foreach (var animation in theme.Animations.Values)
        {
            CollectVariableNames(animation.Value, names);
            foreach (var frame in animation.Keyframes)
                CollectVariableNames(frame.Value, names);
        }

        return [.. names];
    }

    private static void CollectVariableNames(string? text, ISet<string> names)
    {
        const string prefix = "--khamsin-";
        if (string.IsNullOrWhiteSpace(text))
            return;

        var index = 0;
        while (index < text!.Length)
        {
            var start = text.IndexOf(prefix, index, StringComparison.Ordinal);
            if (start < 0)
                return;

            var end = start + prefix.Length;
            while (end < text.Length && (char.IsLetterOrDigit(text[end]) || text[end] is '-' or '_')) end++;

            if (end > start + prefix.Length)
                names.Add(text.Substring(start, end - start));

            index = end;
        }
    }

    /// <summary>
    /// Tailwind v4-compatible preflight. Components and application markup rely on the global
    /// reset (border-box sizing, zeroed margins, form controls inheriting typography). Pass
    /// <c>includePreflight: false</c> to <see cref="Emit"/> when a host application already ships
    /// its own reset.
    /// </summary>
    private static readonly (string Selector, string Declarations)[] PreflightRules =
    [
        ("*,::after,::before,::backdrop", "box-sizing:border-box;border:0 solid;margin:0;padding:0"),
        ("::file-selector-button", "box-sizing:border-box;border:0 solid;margin:0;padding:0"),
        ("html,:host", "-webkit-text-size-adjust:100%;tab-size:4;line-height:1.5;font-family:var(--font-sans,ui-sans-serif,system-ui,sans-serif);font-feature-settings:normal;font-variation-settings:normal;-webkit-tap-highlight-color:transparent"),
        ("hr", "height:0;color:inherit;border-top-width:1px"),
        ("abbr:where([title])", "-webkit-text-decoration:underline dotted;text-decoration:underline dotted"),
        ("h1,h2,h3,h4,h5,h6", "font-size:inherit;font-weight:inherit"),
        ("a", "color:inherit;-webkit-text-decoration:inherit;text-decoration:inherit"),
        ("b,strong", "font-weight:bolder"),
        ("code,kbd,samp,pre", "font-family:var(--font-mono,ui-monospace,SFMono-Regular,Menlo,Monaco,Consolas,\"Liberation Mono\",\"Courier New\",monospace);font-feature-settings:normal;font-variation-settings:normal;font-size:1em"),
        ("small", "font-size:80%"),
        ("sub,sup", "vertical-align:baseline;font-size:75%;line-height:0;position:relative"),
        ("sub", "bottom:-.25em"),
        ("sup", "top:-.5em"),
        ("table", "text-indent:0;border-color:inherit;border-collapse:collapse"),
        (":-moz-focusring", "outline:auto"),
        ("progress", "vertical-align:baseline"),
        ("summary", "display:list-item"),
        ("ol,ul,menu", "list-style:none"),
        ("img,svg,video,canvas,audio,iframe,embed,object", "vertical-align:middle;display:block"),
        ("img,video", "max-width:100%;height:auto"),
        ("button,input,select,optgroup,textarea", "font:inherit;font-feature-settings:inherit;font-variation-settings:inherit;letter-spacing:inherit;color:inherit;opacity:1;background-color:#0000;border-radius:0"),
        ("::file-selector-button", "font:inherit;font-feature-settings:inherit;font-variation-settings:inherit;letter-spacing:inherit;color:inherit;opacity:1;background-color:#0000;border-radius:0"),
        (":where(select:is([multiple],[size])) optgroup", "font-weight:bolder"),
        (":where(select:is([multiple],[size])) optgroup option", "padding-inline-start:20px"),
        ("::file-selector-button", "margin-inline-end:4px"),
        ("::placeholder", "opacity:1;color:color-mix(in oklab,currentcolor 50%,transparent)"),
        ("textarea", "resize:vertical"),
        ("::-webkit-search-decoration", "-webkit-appearance:none"),
        ("::-webkit-date-and-time-value", "min-height:1lh;text-align:inherit"),
        ("::-webkit-datetime-edit", "display:inline-flex"),
        ("::-webkit-datetime-edit-fields-wrapper", "padding:0"),
        ("::-webkit-datetime-edit-year-field,::-webkit-datetime-edit-month-field,::-webkit-datetime-edit-day-field,::-webkit-datetime-edit-hour-field,::-webkit-datetime-edit-minute-field,::-webkit-datetime-edit-second-field,::-webkit-datetime-edit-millisecond-field,::-webkit-datetime-edit-meridiem-field", "padding-block:0"),
        ("::-webkit-calendar-picker-indicator", "line-height:1"),
        (":-moz-ui-invalid", "box-shadow:none"),
        ("button,input:where([type=button],[type=reset],[type=submit])", "appearance:button"),
        ("::file-selector-button", "appearance:button"),
        ("::-webkit-inner-spin-button,::-webkit-outer-spin-button", "height:auto"),
        ("[hidden]:where(:not([hidden=until-found]))", "display:none !important"),
    ];

    private static void AppendPreflightMinified(StringBuilder builder)
    {
        builder.Append("@layer base{");
        foreach (var rule in PreflightRules)
            builder.Append(rule.Selector).Append('{').Append(rule.Declarations).Append('}');

        builder.Append('}');
    }

    private static void AppendPreflightReadable(StringBuilder builder)
    {
        builder.Append("@layer base {\n");
        foreach (var rule in PreflightRules)
        {
            builder.Append("  ").Append(rule.Selector).Append(" {\n");
            foreach (var declaration in SplitDeclarations(rule.Declarations))
                builder.Append("    ").Append(FormatDeclaration(declaration)).Append(";\n");

            builder.Append("  }\n");
        }

        builder.Append("}\n\n");
    }

    private static void WriteReadableRules(StringBuilder builder, List<CssRule> rules)
    {
        // Rules sit inside "@layer utilities {", so the first level is indented two spaces.
        const int baseIndent = 2;
        var open = new List<string>();
        foreach (var rule in rules)
        {
            var common = CommonPrefix(open, rule.Wrappers);
            while (open.Count > common)
            {
                open.RemoveAt(open.Count - 1);
                builder.Append(' ', open.Count * 2 + baseIndent).Append("}\n");
            }

            for (var i = common; i < rule.Wrappers.Count; i++)
            {
                builder.Append(' ', i * 2 + baseIndent).Append(rule.Wrappers[i]).Append(" {\n");
                open.Add(rule.Wrappers[i]);
            }

            var indent = new string(' ', open.Count * 2 + baseIndent);
            AppendReadableRule(builder, rule, indent, $"{indent}  ");
        }

        while (open.Count > 0)
        {
            open.RemoveAt(open.Count - 1);
            builder.Append(' ', open.Count * 2 + baseIndent).Append("}\n");
        }
    }

    private static int CommonPrefix(List<string> open, IReadOnlyList<string> wrappers)
    {
        var length = Math.Min(open.Count, wrappers.Count);
        var index = 0;
        while (index < length && string.Equals(open[index], wrappers[index], StringComparison.Ordinal)) index++;

        return index;
    }

    private static void AppendReadableRule(StringBuilder builder, CssRule rule, string selectorIndent, string declarationIndent)
    {
        builder.Append(selectorIndent).Append(rule.Selector).Append(" {\n");
        foreach (var declaration in SplitDeclarations(rule.Declarations)) 
            builder.Append(declarationIndent).Append(FormatDeclaration(declaration)).Append(";\n");

        builder.Append(selectorIndent).Append("}\n");
    }

    /// <summary>Splits declaration text into one declaration per entry, honouring nested values.</summary>
    private static IEnumerable<string> SplitDeclarations(string declarations)
    {
        var parts = CssSyntax.SplitTopLevel(declarations, ';');
        if (parts is null)
        {
            if (declarations.Length > 0) yield return declarations;

            yield break;
        }

        foreach (var part in parts)
            if (part.Length > 0)
                yield return part;
    }

    private static string FormatDeclaration(string declaration)
    {
        var colon = declaration.IndexOf(':');
        var text = colon < 0
            ? declaration
            : $"{declaration.Substring(0, colon)}: {declaration.Substring(colon + 1)}";

        if (text.EndsWith("!important", StringComparison.Ordinal)) 
            text = $"{text.Substring(0, text.Length - "!important".Length)} !important";

        return text;
    }

    private static void WriteRules(StringBuilder builder, List<CssRule> rules, bool minify)
    {
        var open = new List<string>();
        foreach (var rule in rules)
        {
            var common = CommonPrefix(open, rule.Wrappers);
            while (open.Count > common)
            {
                open.RemoveAt(open.Count - 1);
                builder.Append('}');
            }

            for (var i = common; i < rule.Wrappers.Count; i++)
            {
                builder.Append(rule.Wrappers[i]).Append('{');
                open.Add(rule.Wrappers[i]);
            }

            AppendRule(builder, rule);
        }

        while (open.Count > 0)
        {
            open.RemoveAt(open.Count - 1);
            builder.Append('}');
        }
    }

    private static void AppendRule(StringBuilder builder, CssRule rule) => builder.Append(rule.Selector).Append('{').Append(rule.Declarations).Append('}');

    private static List<CssRule> BuildRules(IEnumerable<ParsedClass> classes, Theme theme)
    {
        var variants = VariantRegistry.Create(theme);
        var variantOrder = BuildVariantOrder(classes, variants);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var rules = new List<CssRule>();

        foreach (var parsed in classes)
        {
            if (!seen.Add(parsed.Raw))
                continue;

            var bound = new BoundValue(
                parsed.Value ?? string.Empty,
                parsed.Modifier,
                parsed.IsArbitrary,
                parsed.IsCssVariable);

            if (!UtilityCss.TryBuildDeclarations(parsed.Entry, bound, parsed.Negative, theme, out var declarations))
                continue;

            var selector = "." + CssEscaper.Escape(parsed.Raw);
            var wrappers = new List<(string Text, int Weight, int Index)>(2);
            var mask = BigInteger.Zero;

            foreach (var variantName in parsed.Variants)
            {
                if (!variants.TryGet(variantName, out var variant))
                    continue;

                if (variantOrder.TryGetValue(variantName, out var order))
                    mask |= BigInteger.One << order;

                switch (variant.Kind)
                {
                    case VariantKind.Prefix:
                        selector = variant.SelectorPrefix + selector;
                        break;
                    case VariantKind.Pseudo:
                        selector += variant.Pseudo;
                        break;
                    case VariantKind.Media:
                        wrappers.Add(("@media " + variant.Media, variant.Weight, order));
                        break;
                    case VariantKind.Supports:
                        wrappers.Add(("@supports " + variant.Media, variant.Weight, order));
                        break;
                    case VariantKind.AtRule:
                        wrappers.Add((variant.Media!, variant.Weight, order));
                        break;
                    case VariantKind.Selector:
                        selector = variant.SelectorPrefix!.Replace("&", selector);
                        break;
                }

                // Variants such as hover carry a media guard in addition to their selector.
                if (variant.Media is not null &&
                    variant.Kind is VariantKind.Prefix or VariantKind.Pseudo or VariantKind.Selector)
                    wrappers.Add(("@media " + variant.Media, variant.Weight, order));
            }

            if (parsed.Entry.ChildSelector != null && parsed.Entry.ChildDeclarations is not { Length: > 0 })
                selector += parsed.Entry.ChildSelector;

            if (NeedsGeneratedContent(parsed.Variants) &&
                declarations.IndexOf("content:", StringComparison.Ordinal) < 0) declarations += ";content:var(--khamsin-content,\"\")";

            // Higher-order variants wrap lower-order ones, so md:hover nests hover inside md.
            wrappers.Sort(static (left, right) =>
            {
                var byWeight = right.Weight.CompareTo(left.Weight);
                return byWeight != 0 ? byWeight : left.Index.CompareTo(right.Index);
            });

            var wrapperText = new string[wrappers.Count];
            for (var i = 0; i < wrappers.Count; i++) wrapperText[i] = wrappers[i].Text;

            var wrapperKey = string.Join("|", wrapperText);
            if (declarations.Length == 0)
                continue; // A child-only static emits its child rule alone.

            // container sorts with Tailwind's component slot, ahead of every other utility.
            var orderSource = parsed.Entry.BreakpointContainer ? "--tw-container-component:1" : declarations;
            var ruleOrder = PropertyOrder.Of(orderSource, parsed.Entry.Order, out var secondaryOrder);
            var rank = ComputeRank(parsed.Entry, parsed.Value ?? string.Empty, parsed.IsArbitrary, parsed.IsCssVariable, parsed.Negative);
            rules.Add(new CssRule(
                parsed.Raw,
                selector,
                UtilityCss.ApplyImportant(declarations, parsed.Important),
                wrapperText,
                wrapperKey,
                mask,
                ruleOrder,
                secondaryOrder,
                rank));

            if (parsed.Entry.BreakpointContainer)
            {
                // One max-width step per breakpoint. The steps keep the parent's sort key, so they
                // stay next to it and a later max-w-* still wins, as in Tailwind.
                var step = 0;
                foreach (var breakpoint in VariantRegistry.OrderedBreakpoints(theme))
                {
                    var stepWrappers = new string[wrapperText.Length + 1];
                    Array.Copy(wrapperText, stepWrappers, wrapperText.Length);
                    stepWrappers[wrapperText.Length] = $"@media (min-width:{breakpoint.Value})";
                    rules.Add(new CssRule(
                        $"{parsed.Raw}>{step++:D3}",
                        selector,
                        UtilityCss.ApplyImportant($"max-width:{breakpoint.Value}", parsed.Important),
                        stepWrappers,
                        wrapperKey,
                        mask,
                        ruleOrder,
                        secondaryOrder,
                        rank));
                }
            }

            if (parsed.Entry.ChildDeclarations is { Length: > 0 } childDeclarations)
            {
                // A nested `& sel { … }` block emits its own rule; the `>` suffix keeps it sorted
                // directly after the parent rule under the ordinal tie-break.
                rules.Add(new CssRule(
                    parsed.Raw + ">",
                    selector + parsed.Entry.ChildSelector,
                    UtilityCss.ApplyImportant(childDeclarations, parsed.Important),
                    wrapperText,
                    wrapperKey,
                    mask,
                    PropertyOrder.Of(childDeclarations, parsed.Entry.Order, out var childSecondaryOrder),
                    childSecondaryOrder,
                    ComputeRank(parsed.Entry, parsed.Value ?? string.Empty, parsed.IsArbitrary, parsed.IsCssVariable, parsed.Negative)));
            }
        }

        return rules;
    }

    /// <summary>
    /// Tailwind orders variants with a bitmask: every distinct variant receives one bit, and a
    /// class ORs the bits of its full variant sequence. Arbitrary selectors sort last; everything
    /// else sorts by the variant's Tailwind order weight.
    /// </summary>
    private static Dictionary<string, int> BuildVariantOrder(IEnumerable<ParsedClass> classes, VariantRegistry variants)
    {
        var entries = new Dictionary<string, VariantDefinition>(StringComparer.Ordinal);
        foreach (var parsed in classes)
        foreach (var name in parsed.Variants)
            if (!entries.ContainsKey(name) && variants.TryGet(name, out var definition))
                entries.Add(name, definition);

        var ordered = entries.ToList();
        ordered.Sort(static (left, right) =>
        {
            var leftArbitrary = IsArbitrarySelector(left.Key, left.Value);
            var rightArbitrary = IsArbitrarySelector(right.Key, right.Value);
            if (leftArbitrary != rightArbitrary)
                return leftArbitrary ? 1 : -1;

            var byWeight = left.Value.Weight.CompareTo(right.Value.Weight);
            return byWeight != 0 ? byWeight : string.CompareOrdinal(left.Key, right.Key);
        });

        var map = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < ordered.Count; i++) map.Add(ordered[i].Key, i);
        return map;
    }

    private static bool IsArbitrarySelector(string name, VariantDefinition definition)
        => name.Length > 0 && name[0] == '[' && definition.Kind is VariantKind.Selector or VariantKind.AtRule;

    /// <summary>
    /// Within one utility family every value shares the entry's Order, so the value's scale
    /// position decides the cascade (Tailwind: text-2xl beats text-xs, p-10 beats p-2 and
    /// font-black beats font-bold). Named values rank by their declared position, bare numbers by
    /// magnitude, keywords after numbers and arbitrary values last; negatives trail the positive
    /// form. Dictionary enumeration preserves the declaration order of the registry arrays.
    /// </summary>
    private static int ComputeRank(UtilityEntry entry, string value, bool arbitrary, bool cssVariable, bool negative)
    {
        int rank;
        if (arbitrary || cssVariable)
            rank = 800_000_000;
        else if (entry.Values is not null && TryIndexOf(entry.Values.Keys, value, out var index))
            rank = index;
        else if (entry.Keywords is not null && TryIndexOf(entry.Keywords.Keys, value, out index))
            rank = 2_000_000 + index;
        else if (TryParseLeadingNumber(value, out var number))
            rank = 1_000_000 + (int)Math.Min(number, 100_000);
        else
            rank = 1_500_000;

        return rank * 2 + (negative ? 1 : 0);
    }

    private static bool TryIndexOf(IEnumerable<string> keys, string value, out int index)
    {
        index = 0;
        foreach (var key in keys)
        {
            if (string.Equals(key, value, StringComparison.Ordinal))
                return true;

            index++;
        }

        return false;
    }

    private static bool TryParseLeadingNumber(string value, out double number)
    {
        var slash = value.IndexOf('/');
        var head = slash < 0 ? value : value.Substring(0, slash);
        return double.TryParse(head, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out number);
    }

    private static bool NeedsGeneratedContent(IReadOnlyList<string> variants) =>
        variants.Any(t =>
            string.Equals(t, "before", StringComparison.Ordinal) ||
            string.Equals(t, "after", StringComparison.Ordinal));

    private static int CompareRules(CssRule left, CssRule right)
    {
        var byMask = left.Mask.CompareTo(right.Mask);
        if (byMask != 0)
            return byMask;

        var byWrapper = string.CompareOrdinal(left.SortKey, right.SortKey);
        if (byWrapper != 0)
            return byWrapper;

        var byOrder = left.Order.CompareTo(right.Order);
        if (byOrder != 0)
            return byOrder;

        var bySecondary = left.SecondaryOrder.CompareTo(right.SecondaryOrder);
        if (bySecondary != 0)
            return bySecondary;

        var byRank = left.Rank.CompareTo(right.Rank);
        return byRank != 0 ? byRank : string.CompareOrdinal(left.Raw, right.Raw);
    }

    /// <summary>
    /// Merges adjacent rules with identical wrappers and declarations into one selector list,
    /// matching Tailwind's sibling-rule folding (first/last/odd/even and equal arbitrary variants).
    /// </summary>
    private static List<CssRule> MergeAdjacent(List<CssRule> rules)
    {
        if (rules.Count < 2)
            return rules;

        var merged = new List<CssRule>(rules.Count);
        foreach (var rule in rules)
        {
            if (merged.Count > 0)
            {
                var previous = merged[merged.Count - 1];
                if (string.Equals(previous.Declarations, rule.Declarations, StringComparison.Ordinal) &&
                    WrappersEqual(previous.Wrappers, rule.Wrappers))
                {
                    merged[merged.Count - 1] = previous with { Selector = $"{previous.Selector},{rule.Selector}" };
                    continue;
                }
            }

            merged.Add(rule);
        }

        return merged;
    }

    private static bool WrappersEqual(IReadOnlyList<string> left, IReadOnlyList<string> right)
    {
        if (left.Count != right.Count)
            return false;

        for (var i = 0; i < left.Count; i++)
            if (!string.Equals(left[i], right[i], StringComparison.Ordinal))
                return false;

        return true;
    }

    private sealed record CssRule(
        string Raw,
        string Selector,
        string Declarations,
        IReadOnlyList<string> Wrappers,
        string SortKey,
        BigInteger Mask,
        int Order,
        int SecondaryOrder,
        int Rank);
}
