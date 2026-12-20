using System.Globalization;
using System.Text;

namespace Khamsin;

/// <summary>Turns a bound utility into declaration text. All output is minified CSS.</summary>
internal static class UtilityCss
{
    internal static bool TryBuildDeclarations(UtilityEntry entry, in BoundValue value, bool negative, Theme theme, out string declarations)
    {
        declarations = string.Empty;

        // bg-linear-to-r/oklch: the gradient as usual, then its interpolation clause.
        if (value.Modifier is not null && entry.Modifier == UtilityModifier.Interpolation)
        {
            if (!TryBuildDeclarations(entry, value with { Modifier = null }, negative, theme, out var gradient) ||
                !TryInsertInterpolation(gradient, value.Modifier, out declarations))
                return false;

            return true;
        }

        // text-[14px]/6 and text-(--size)/6: the size as usual, then the line height.
        if (value.Modifier is not null && entry.Modifier == UtilityModifier.LineHeight && (value.Arbitrary || value.CssVariable))
        {
            if (!TryBuildDeclarations(entry, value with { Modifier = null }, negative, theme, out var sized) ||
                !TryFormatLineHeight(value.Modifier, out var lineHeight))
                return false;

            declarations = sized + ";line-height:" + lineHeight;
            return true;
        }

        // -tracking-wide: each declaration of the named value is negated.
        if (negative && entry.NegatesValues && value is { Arbitrary: false, CssVariable: false } &&
            entry.Values is not null && !IsDigits(value.Value) && entry.Values.TryGetValue(value.Value, out var named))
        {
            var parts = named.Split(';');
            for (var i = 0; i < parts.Length; i++)
            {
                var colon = parts[i].IndexOf(':');
                if (colon > 0)
                    parts[i] = $"{parts[i].Substring(0, colon)}:calc({parts[i].Substring(colon + 1)} * -1)";
            }

            declarations = string.Join(";", parts);
            return true;
        }

        // Negative enum values (for example -rotate-45) negate the token through calc against the
        // value template; the fixed declaration map only knows the positive form. The unit suffix
        // that follows {v} in the template moves inside the calc.
        if (negative && entry.Kind == UtilityKind.Enum && entry.Template != null && !string.IsNullOrEmpty(value.Value) &&
            value is { Arbitrary: false, CssVariable: false })
        {
            // Every {v} and the unit glued to it are negated: rotate:{v}deg becomes
            // rotate:calc(45deg * -1) and skewX({v}deg) skewY({v}deg) negates both axes. A bare
            // number needs no calc: -order-1 is simply order:-1.
            var template = entry.Template;
            var builder = new StringBuilder(template.Length + 32);
            var at = 0;
            while (true)
            {
                var placeholder = template.IndexOf("{v}", at, StringComparison.Ordinal);
                if (placeholder < 0)
                {
                    builder.Append(template, at, template.Length - at);
                    break;
                }

                builder.Append(template, at, placeholder - at);
                var unitEnd = placeholder + 3;
                while (unitEnd < template.Length && (char.IsLetter(template[unitEnd]) || template[unitEnd] == '%'))
                    unitEnd++;

                var unit = template.Substring(placeholder + 3, unitEnd - placeholder - 3);
                if (unit.Length == 0 && IsDigits(value.Value))
                    builder.Append(value.Value == "0" ? "0" : "-" + value.Value);
                else
                    builder.Append("calc(").Append(value.Value).Append(unit).Append(" * -1)");

                at = unitEnd;
            }

            declarations = builder.ToString();
            return true;
        }

        if (value is { Arbitrary: false, CssVariable: false } && entry.Values != null && entry.Values.TryGetValue(value.Value, out var fixedDeclarations))
        {
            if (value.Modifier is null || entry.Modifier == UtilityModifier.None)
            {
                declarations = fixedDeclarations;
                return true;
            }

            return TryApplyModifier(entry, value, fixedDeclarations, theme, out declarations);
        }

        if (entry.Template is null && entry.ArbitraryTemplate is null)
            return false;

        // Spacing and color utilities always carry a base template; enum/arbitrary utilities may
        // rely on the arbitrary template alone.
        var baseTemplate = entry.Template!;

        // Labeled utilities (for example @container/{name}) substitute the label into the template.
        if (entry.AcceptsLabel && !string.IsNullOrEmpty(value.Value) && !value.Arbitrary && !value.CssVariable)
        {
            declarations = baseTemplate.Replace("{v}", value.Value);
            return true;
        }

        switch (entry.Kind)
        {
            case UtilityKind.Spacing:
            {
                if (value.Arbitrary)
                {
                    if (!TryDecodeArbitraryValue(value.Value, out var raw))
                        return false;

                    var arbitraryValue = negative ? $"calc({raw} * -1)" : raw;
                    declarations = baseTemplate.Replace("{v}", arbitraryValue);
                    return true;
                }

                if (value.CssVariable)
                {
                    if (!TryUnwrapCssVariable(value.Value, out var name))
                        return false;

                    var reference = $"var({name})";
                    declarations = baseTemplate.Replace("{v}", negative ? $"calc({reference} * -1)" : reference);
                    return true;
                }

                if (entry.Keywords != null && entry.Keywords.TryGetValue(value.Value, out var keyword))
                {
                    declarations = baseTemplate.Replace("{v}", keyword);
                    return true;
                }

                if (SpacingScale.TryFormatFraction(value.Value, negative, out var fraction))
                {
                    declarations = baseTemplate.Replace("{v}", fraction);
                    return true;
                }

                if (!SpacingScale.TryFormat(value.Value, negative, out var spacing))
                    return false;

                declarations = baseTemplate.Replace("{v}", spacing);
                return true;
            }

            case UtilityKind.Color:
            {
                if (!TryBuildColor(value, theme, out var color))
                    return false;

                declarations = baseTemplate.Replace("{v}", color);
                return true;
            }

            case UtilityKind.Enum:
            case UtilityKind.Arbitrary:
            {
                var template = (entry.ArbitraryTemplate ?? entry.Template)!;
                string raw;
                if (value.CssVariable)
                {
                    if (!TryUnwrapCssVariable(value.Value, out var name))
                        return false;

                    raw = $"var({name})";
                }
                else if (value.Arbitrary)
                {
                    if (!TryDecodeArbitraryValue(value.Value, out raw))
                        return false;

                    if (value.NumberToLength && ArbitraryValue.IsNumber(raw))
                        raw += "px";

                    if (string.Equals(entry.Group, "bg-position", StringComparison.Ordinal))
                        raw = NormalizeBackgroundPosition(raw);
                }
                else if (entry.AcceptsFraction && (entry.FractionTemplate ?? entry.Template) is { } fractionTemplate &&
                         UtilityEntry.IsCanonicalRatio(value.Value))
                {
                    declarations = fractionTemplate.Replace("{v}", value.Value);
                    return true;
                }
                else if (entry.AcceptsPercentage && entry.Template != null && UtilityEntry.IsCanonicalPercentage(value.Value))
                {
                    declarations = entry.Template.Replace("{v}", value.Value);
                    return true;
                }
                else if (entry.AcceptsNumber && entry.Template != null && IsDigits(value.Value))
                {
                    // Bare numeric values (order-13) substitute straight into the base template;
                    // a number scale folds calc(--value(integer) * f) into the formatted product.
                    var numeric = value.Value;
                    if (entry.NumberScale is not null)
                        numeric = ApplyNumberScale(numeric, entry.NumberScale);

                    declarations = entry.Template.Replace("{v}", numeric);
                    return true;
                }
                else
                {
                    return false;
                }

                // Negative arbitrary and variable values negate through calc: -rotate-[45deg]
                // becomes calc(45deg * -1), matching Tailwind.
                if (negative)
                    raw = $"calc({raw} * -1)";

                declarations = template.Replace("{v}", raw);
                return true;
            }

            default:
                return false;
        }
    }

    /// <summary>
    /// Builds non-color background declarations for arbitrary <c>bg-[…]</c> values.
    /// </summary>
    private static string NormalizeBackgroundPosition(string raw)
    {
        var parts = SplitWhitespace(raw);
        if (parts.Count is < 1 or > 2)
            return raw;

        if (parts.Count == 1)
            return parts[0] switch
            {
                "center" => "50%",
                "left" => "0",
                "right" => "100%",
                _ => parts[0],
            };

        var first = parts[0];
        var second = parts[1];
        var firstVertical = first is "top" or "bottom";
        var secondHorizontal = second is "left" or "right";
        if (firstVertical && secondHorizontal)
            (first, second) = (second, first);

        var x = first switch
        {
            "left" => "0",
            "right" => "100%",
            "center" => "50%",
            _ => first,
        };
        var y = second switch
        {
            "top" => "0",
            "bottom" => "100%",
            "center" => "50%",
            _ => second,
        };

        return x == "50%" && y == "50%" ? "50%" : $"{x} {y}";
    }

    private static List<string> SplitWhitespace(string value)
    {
        var parts = new List<string>();
        var index = 0;
        while (index < value.Length)
        {
            while (index < value.Length && char.IsWhiteSpace(value[index])) index++;
            var start = index;
            var depth = 0;
            while (index < value.Length)
            {
                var c = value[index];
                if (c == '(')
                    depth++;
                else if (c == ')')
                    depth--;
                else if (char.IsWhiteSpace(c) && depth == 0)
                    break;

                index++;
            }

            if (index > start)
                parts.Add(value.Substring(start, index - start));
        }

        return parts;
    }

    /// <summary>
    /// Applies <c>text-sm/6</c> (line height) or <c>shadow-lg/20</c> (shadow color alpha) to the
    /// declarations of a named value.
    /// </summary>
    private static bool TryApplyModifier(UtilityEntry entry, in BoundValue value, string fixedDeclarations, Theme theme, out string declarations)
    {
        declarations = string.Empty;
        var modifier = value.Modifier!;
        string? arbitrary = null;
        if (modifier[0] == '[' && !TryDecodeArbitraryValue(modifier, out arbitrary))
            return false;

        var parts = fixedDeclarations.Split(';');
        switch (entry.Modifier)
        {
            case UtilityModifier.LineHeight:
            {
                if (!TryFormatLineHeight(modifier, out var lineHeight))
                    return false;

                var replaced = false;
                for (var i = 0; i < parts.Length; i++)
                {
                    if (!parts[i].StartsWith("line-height:", StringComparison.Ordinal))
                        continue;

                    parts[i] = "line-height:" + lineHeight;
                    replaced = true;
                }

                if (!replaced)
                    return false;

                declarations = string.Join(";", parts);
                return true;
            }

            case UtilityModifier.Alpha:
            {
                var alpha = arbitrary ??
                            (TryUnwrapCssVariable(modifier, out var variable) ? $"var({variable})" : modifier + "%");
                for (var i = 0; i < parts.Length; i++)
                {
                    var colon = parts[i].IndexOf(':');
                    if (colon < 0 || parts[i].StartsWith("--khamsin-shadow-colored:", StringComparison.Ordinal))
                        continue;

                    var property = parts[i].Substring(0, colon);
                    var text = ResolveShadowToken(parts[i].Substring(colon + 1), theme);
                    parts[i] = property + ":" + ShadowColors.WithAlpha(text, alpha);
                }

                declarations = string.Join(";", parts);
                return true;
            }

            default:
                return false;
        }
    }

    /// <summary>
    /// Adds <c>in oklch</c> after the gradient's position (<c>to right in oklch,…</c>), or in
    /// front of the stops when it has none (<c>conic-gradient(in oklch,…)</c>).
    /// </summary>
    private static bool TryInsertInterpolation(string declarations, string modifier, out string result)
    {
        result = string.Empty;
        string clause;
        if (modifier[0] == '[')
        {
            if (!TryDecodeArbitraryValue(modifier, out var raw))
                return false;

            clause = raw.StartsWith("in ", StringComparison.Ordinal) ? raw : "in " + raw;
        }
        else if (!UtilityEntry.Interpolations.TryGetValue(modifier, out clause!))
        {
            return false;
        }

        var open = declarations.IndexOf("-gradient(", StringComparison.Ordinal);
        if (open < 0)
            return false;

        var start = open + "-gradient(".Length;
        if (string.CompareOrdinal(declarations, start, "var(--khamsin-gradient-stops", 0, 28) == 0)
        {
            result = declarations.Substring(0, start) + clause + "," + declarations.Substring(start);
            return true;
        }

        var comma = CssSyntax.IndexOfTopLevel(declarations.Substring(start), ',');
        if (comma < 0)
            return false;

        result = declarations.Substring(0, start + comma) + " " + clause + declarations.Substring(start + comma);
        return true;
    }

    /// <summary><c>6</c> → the spacing step, <c>loose</c> → 2, <c>[1.7]</c> → 1.7.</summary>
    private static bool TryFormatLineHeight(string modifier, out string lineHeight)
    {
        if (modifier[0] == '[')
            return TryDecodeArbitraryValue(modifier, out lineHeight);

        if (UtilityEntry.LineHeights.TryGetValue(modifier, out lineHeight!))
            return true;

        return SpacingScale.TryFormat(modifier, false, out lineHeight);
    }

    /// <summary>Inlines <c>var(--shadow-lg)</c> so its colors can take an alpha.</summary>
    private static string ResolveShadowToken(string value, Theme theme)
    {
        const string prefix = "var(--shadow";
        if (!value.StartsWith(prefix, StringComparison.Ordinal) || !value.EndsWith(")", StringComparison.Ordinal))
            return value;

        var name = value.Substring(prefix.Length, value.Length - prefix.Length - 1);
        var key = name.Length == 0 ? string.Empty : name.StartsWith("-", StringComparison.Ordinal) ? name.Substring(1) : null;
        return key is not null && theme.Shadows.TryGetValue(key, out var shadow) ? shadow : value;
    }

    private static bool TryBuildColor(in BoundValue value, Theme theme, out string color)
    {
        color = string.Empty;

        if (value.CssVariable)
        {
            if (!TryUnwrapCssVariable(value.Value, out var name))
                return false;

            color = $"var({name})";
        }
        else if (value.Arbitrary)
        {
            if (!TryDecodeArbitraryValue(value.Value, out var raw))
                return false;

            color = raw;
        }
        else if (value.Value == "inherit")
        {
            color = "inherit";
        }
        else if (theme.IsKnownColor(value.Value))
        {
            color = $"var(--color-{value.Value})";
        }
        else
        {
            return false;
        }

        if (value.Modifier is null)
            return true;

        string opacity;
        if (value.Modifier.Length > 2 && value.Modifier[0] == '[' && value.Modifier[value.Modifier.Length - 1] == ']')
        {
            if (!TryDecodeArbitraryValue(value.Modifier, out var raw))
                return false;

            // color-mix() needs a percentage: bg-red-500/[.35] means 35%, as in Tailwind.
            opacity = double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var fraction)
                ? (fraction * 100).ToString("0.######", CultureInfo.InvariantCulture) + "%"
                : raw;
        }
        else
        {
            opacity = TryUnwrapCssVariable(value.Modifier, out var variable) ? $"var({variable})" : $"{value.Modifier}%";
        }

        color = $"color-mix(in oklab,{color} {opacity},transparent)";
        return true;
    }

    /// <summary>Decodes a utility-valued bracket token, stripping its type hint first.</summary>
    internal static bool TryDecodeArbitraryValue(string token, out string raw)
    {
        raw = string.Empty;
        if (!ArbitraryValue.TryParseToken(token, out var parsed))
            return false;

        raw = parsed.Decoded;
        return true;
    }

    internal static bool TryUnwrapArbitrary(string token, out string raw)
    {
        raw = string.Empty;
        if (token.Length < 3 || token[0] != '[' || token[token.Length - 1] != ']')
            return false;

        var inner = token.Substring(1, token.Length - 2).Trim();
        if (inner.Length == 0)
            return false;

        if (CssSyntax.HasUnsafeValueCharacter(inner))
            return false;

        if (!CssSyntax.IsBalanced(inner))
            return false;

        raw = ArbitraryValue.Decode(inner);
        return true;
    }

    internal static bool TryUnwrapCssVariable(string token, out string name)
    {
        name = string.Empty;
        if (token.Length < 4 || token[0] != '(' || token[token.Length - 1] != ')')
            return false;

        var inner = token.Substring(1, token.Length - 2).Trim();
        if (!inner.StartsWith("--", StringComparison.Ordinal) || inner.Length == 2)
            return false;

        for (var i = 2; i < inner.Length; i++)
        {
            var c = inner[i];
            var valid = c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '-' or '_';
            if (!valid)
                return false;
        }

        name = inner;
        return true;
    }

    /// <summary>
    /// Folds the number-scale idiom: multiplies the bound integer by the factor and formats the
    /// product with <see cref="SpacingScale"/>-style precision, mirroring the factor's
    /// leading-zero style (<c>* 0.01</c> keeps <c>0.75</c>, <c>* .01</c> yields <c>.75</c>).
    /// </summary>
    private static string ApplyNumberScale(string digits, string factor)
    {
        if (!double.TryParse(factor, NumberStyles.Float, CultureInfo.InvariantCulture, out var multiplier))
            return $"calc({factor} * {digits})"; // A variable factor such as var(--spacing).

        if (!double.TryParse(digits, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
            return digits;

        var formatted = (number * multiplier).ToString("0.######", CultureInfo.InvariantCulture);
        if (factor.StartsWith(".") && formatted.StartsWith("0."))
            formatted = formatted.Substring(1);

        return formatted;
    }

    private static bool IsDigits(string value)
    {
        if (value.Length == 0)
            return false;

        foreach (var c in value)
            if (c is < '0' or > '9')
                return false;

        return true;
    }

    internal static string ApplyImportant(string declarations, bool important)
    {
        if (!important)
            return declarations;

        var parts = (IEnumerable<string>?)CssSyntax.SplitTopLevel(declarations, ';') ?? declarations.Split(';');
        var builder = new StringBuilder(declarations.Length + 64);
        foreach (var part in parts)
        {
            if (part.Length == 0)
                continue;

            if (builder.Length > 0) builder.Append(';');

            builder.Append(part).Append("!important");
        }

        return builder.ToString();
    }
}
