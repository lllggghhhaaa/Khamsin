using System.Globalization;
using System.Text;

namespace Khamsin;

/// <summary>Turns a bound utility into declaration text. All output is minified CSS.</summary>
internal static class UtilityCss
{
    internal static bool TryBuildDeclarations(UtilityEntry entry, in BoundValue value, bool negative, Theme theme, out string declarations)
    {
        declarations = string.Empty;

        // Negative enum values (for example -rotate-45) negate the token through calc against the
        // value template; the fixed declaration map only knows the positive form. The unit suffix
        // that follows {v} in the template moves inside the calc.
        if (negative && entry.Kind == UtilityKind.Enum && entry.Template != null && !string.IsNullOrEmpty(value.Value))
        {
            var placeholder = entry.Template.IndexOf("{v}", StringComparison.Ordinal);
            var prefix = placeholder >= 0 ? entry.Template.Substring(0, placeholder) : entry.Template;
            var suffix = placeholder >= 0 ? entry.Template.Substring(placeholder + 3) : string.Empty;

            // Structural closers that belong to the template (skewX's parenthesis) wrap the calc
            // instead of living inside it; unit text stays in.
            var trailing = string.Empty;
            while (suffix.EndsWith(")"))
            {
                trailing = ")" + trailing;
                suffix = suffix.Substring(0, suffix.Length - 1);
            }

            // A bare number needs no calc: -order-1 is simply order:-1. Unit-bearing templates keep
            // the calc form so the unit stays inside the negation.
            if (suffix.Length == 0 && IsDigits(value.Value))
            {
                declarations = $"{prefix}{(value.Value == "0" ? "0" : $"-{value.Value}")}{trailing}";
                return true;
            }

            declarations = $"{prefix}calc({value.Value}{suffix} * -1){trailing}";
            return true;
        }

        if (value is { Arbitrary: false, CssVariable: false } && entry.Values != null && entry.Values.TryGetValue(value.Value, out var fixedDeclarations))
        {
            declarations = fixedDeclarations;
            return true;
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

            opacity = raw;
        }
        else
        {
            opacity = $"{value.Modifier}%";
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

        if (inner.IndexOf("/*", StringComparison.Ordinal) >= 0)
            return false;

        foreach (var c in inner)
            if (c is ';' or '{' or '}' or '\r' or '\n')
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
        if (!double.TryParse(digits, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ||
            !double.TryParse(factor, NumberStyles.Float, CultureInfo.InvariantCulture, out var multiplier))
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

        var parts = declarations.Split(';');
        var builder = new StringBuilder(declarations.Length + parts.Length * 10);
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
