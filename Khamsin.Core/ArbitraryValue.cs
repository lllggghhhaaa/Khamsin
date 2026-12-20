using System.Globalization;
using System.Text;

namespace Khamsin;

/// <summary>
/// One arbitrary token split into its optional type hint and decoded value. Tailwind removes the
/// hint before emitting declarations; unknown hints are therefore stripped instead of leaking into
/// CSS. Underscores are decoded contextually: <c>url()</c> payloads and the first argument of
/// <c>var()</c>/<c>theme()</c> keep them, every other underscore becomes a space.
/// </summary>
internal sealed class ArbitraryToken
{
    internal ArbitraryToken(string? hint, string raw, string decoded)
    {
        Hint = hint;
        Raw = raw;
        Decoded = decoded;
    }

    internal string? Hint { get; }

    /// <summary>The payload after the hint, still in its bracket-free source form.</summary>
    internal string Raw { get; }

    /// <summary>The decoded payload used for inference and declaration emission.</summary>
    internal string Decoded { get; }
}

/// <summary>Tailwind-compatible arbitrary-value decoding and type inference.</summary>
internal static class ArbitraryValue
{
    private static readonly HashSet<string> MathFunctions = new(StringComparer.OrdinalIgnoreCase)
    {
        "calc", "min", "max", "clamp", "mod", "rem", "sin", "cos", "tan", "asin", "acos", "atan",
        "atan2", "pow", "sqrt", "hypot", "log", "exp", "round",
    };

    private static readonly HashSet<string> LengthUnits = new(StringComparer.OrdinalIgnoreCase)
    {
        "cm", "mm", "Q", "in", "pc", "pt", "px", "em", "ex", "ch", "rem", "lh", "rlh", "vw", "vh",
        "vmin", "vmax", "vb", "vi", "svw", "svh", "lvw", "lvh", "dvw", "dvh", "cqw", "cqh", "cqi",
        "cqb", "cqmin", "cqmax",
    };

    private static readonly HashSet<string> GenericFamilies = new(StringComparer.OrdinalIgnoreCase)
    {
        "serif", "sans-serif", "monospace", "cursive", "fantasy", "system-ui", "ui-serif",
        "ui-sans-serif", "ui-monospace", "ui-rounded", "emoji", "math", "fangsong",
    };

    private static readonly HashSet<string> AbsoluteSizes = new(StringComparer.OrdinalIgnoreCase)
    {
        "xx-small", "x-small", "small", "medium", "large", "x-large", "xx-large", "xxx-large",
    };

    private static readonly HashSet<string> RelativeSizes = new(StringComparer.OrdinalIgnoreCase)
    {
        "larger", "smaller",
    };

    private static readonly HashSet<string> PositionKeywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "center", "top", "right", "bottom", "left",
    };

    private static readonly HashSet<string> Colors = new(StringComparer.OrdinalIgnoreCase)
    {
        "aliceblue", "antiquewhite", "aqua", "aquamarine", "azure", "beige", "bisque", "black",
        "blanchedalmond", "blue", "blueviolet", "brown", "burlywood", "cadetblue", "chartreuse",
        "chocolate", "coral", "cornflowerblue", "cornsilk", "crimson", "cyan", "darkblue",
        "darkcyan", "darkgoldenrod", "darkgray", "darkgreen", "darkgrey", "darkkhaki",
        "darkmagenta", "darkolivegreen", "darkorange", "darkorchid", "darkred", "darksalmon",
        "darkseagreen", "darkslateblue", "darkslategray", "darkslategrey", "darkturquoise",
        "darkviolet", "deeppink", "deepskyblue", "dimgray", "dimgrey", "dodgerblue", "firebrick",
        "floralwhite", "forestgreen", "fuchsia", "gainsboro", "ghostwhite", "gold", "goldenrod",
        "gray", "green", "greenyellow", "grey", "honeydew", "hotpink", "indianred", "indigo",
        "ivory", "khaki", "lavender", "lavenderblush", "lawngreen", "lemonchiffon", "lightblue",
        "lightcoral", "lightcyan", "lightgoldenrodyellow", "lightgray", "lightgreen", "lightgrey",
        "lightpink", "lightsalmon", "lightseagreen", "lightskyblue", "lightslategray",
        "lightslategrey", "lightsteelblue", "lightyellow", "lime", "limegreen", "linen", "magenta",
        "maroon", "mediumaquamarine", "mediumblue", "mediumorchid", "mediumpurple",
        "mediumseagreen", "mediumslateblue", "mediumspringgreen", "mediumturquoise",
        "mediumvioletred", "midnightblue", "mintcream", "mistyrose", "moccasin", "navajowhite",
        "navy", "oldlace", "olive", "olivedrab", "orange", "orangered", "orchid", "palegoldenrod",
        "palegreen", "paleturquoise", "palevioletred", "papayawhip", "peachpuff", "peru", "pink",
        "plum", "powderblue", "purple", "rebeccapurple", "red", "rosybrown", "royalblue",
        "saddlebrown", "salmon", "sandybrown", "seagreen", "seashell", "sienna", "silver",
        "skyblue", "slateblue", "slategray", "slategrey", "snow", "springgreen", "steelblue",
        "tan", "teal", "thistle", "tomato", "transparent", "turquoise", "violet", "wheat",
        "white", "whitesmoke", "yellow", "yellowgreen", "currentcolor",
    };

    private static readonly HashSet<string> ColorFunctions = new(StringComparer.OrdinalIgnoreCase)
    {
        "rgb", "rgba", "hsl", "hsla", "hwb", "color", "lab", "lch", "oklab", "oklch",
        "light-dark", "color-mix",
    };

    /// <summary>Parses a bracket token, strips a leading type hint and decodes the payload.</summary>
    internal static bool TryParseToken(string token, out ArbitraryToken parsed)
    {
        parsed = null!;
        if (token.Length < 3 || token[0] != '[' || token[token.Length - 1] != ']')
            return false;

        var inner = token.Substring(1, token.Length - 2).Trim();
        if (inner.Length == 0)
            return false;

        if (!CssSyntax.IsBalanced(inner))
            return false;

        if (HasForbidden(inner))
            return false;

        string? hint = null;
        var colon = CssSyntax.IndexOfTopLevel(inner, ':');
        if (colon > 0)
        {
            var candidate = inner.Substring(0, colon).Trim();
            if (IsTypeHint(candidate))
            {
                hint = candidate;
                inner = inner.Substring(colon + 1).Trim();
            }
        }

        if (inner.Length == 0)
            return false;

        var decoded = Decode(inner);
        if (decoded.Length == 0)
            return false;

        parsed = new ArbitraryToken(hint, inner, decoded);
        return true;
    }

    internal static string Decode(string input)
    {
        if (input.Length == 0)
            return input;

        var builder = new StringBuilder(input.Length);
        for (var i = 0; i < input.Length; i++)
        {
            var c = input[i];

            if (c == '\\')
            {
                if (i + 1 >= input.Length)
                {
                    builder.Append(c);
                    continue;
                }

                var escaped = input[i + 1];
                if (escaped == '_')
                {
                    builder.Append('_');
                    i++;
                    continue;
                }

                builder.Append(c).Append(escaped);
                i++;
                continue;
            }

            if (c == '_')
            {
                builder.Append(' ');
                continue;
            }

            if (!IsIdentifierStart(c))
            {
                builder.Append(c);
                continue;
            }

            var start = i;
            while (i < input.Length && IsIdentifierPart(input[i])) i++;

            var name = input.Substring(start, i - start);
            if (i >= input.Length || input[i] != '(')
            {
                builder.Append(name.Replace('_', ' '));
                i--;
                continue;
            }

            // 17rem_minmax(0,1fr): the identifier scan swallowed "rem_minmax". Function names never
            // contain underscores, so everything up to the last one is separate words.
            var underscore = name.LastIndexOf('_');
            if (underscore >= 0)
            {
                builder.Append(name.Substring(0, underscore + 1).Replace('_', ' '));
                name = name.Substring(underscore + 1);
            }

            var close = FindClosingParenthesis(input, i);
            if (close < 0)
            {
                builder.Append(name);
                i--;
                continue;
            }

            var arguments = input.Substring(i + 1, close - i - 1);
            builder.Append(name).Append('(');
            if (IsUrlFunction(name))
            {
                builder.Append(PreserveUrl(arguments));
            }
            else if (IsVariableFunction(name))
            {
                var comma = CssSyntax.IndexOfTopLevel(arguments, ',');
                if (comma < 0)
                {
                    builder.Append(PreserveFirstArgument(arguments));
                }
                else
                {
                    builder.Append(PreserveFirstArgument(arguments.Substring(0, comma)));
                    builder.Append(',');
                    builder.Append(Decode(arguments.Substring(comma + 1)));
                }
            }
            else
            {
                var decoded = Decode(arguments);
                if (MathFunctions.Contains(name) && IsMathFunctionName(name))
                    decoded = AddMathSpacing(decoded);

                builder.Append(decoded);
            }

            builder.Append(')');
            i = close;
        }

        return builder.ToString();
    }

    /// <summary>True when the decoded value satisfies a Tailwind data type predicate.</summary>
    internal static bool Matches(string type, string value) =>
        type switch
        {
            "color" => IsColor(value),
            "length" => IsLength(value),
            "percentage" => IsPercentage(value),
            "number" => IsNumber(value),
            "position" => IsPosition(value),
            "bg-size" => IsBackgroundSize(value),
            "family-name" => IsFamilyName(value),
            "generic-name" => IsGenericName(value),
            "absolute-size" => AbsoluteSizes.Contains(value),
            "relative-size" => RelativeSizes.Contains(value),
            "line-width" => IsLineWidth(value),
            "image" => IsImage(value),
            "url" => StartsWithFunction(value, "url"),
            _ => false
        };

    internal static bool IsColor(string value)
    {
        if (value.Length == 0)
            return false;

        if (value[0] == '#')
            return value.Length > 1;

        if (Colors.Contains(value))
            return true;

        return StartsWithAnyColorFunction(value);
    }

    internal static bool IsLength(string value)
    {
        if (value is "0" or "-0")
            return true;

        var number = ReadDimension(value, out var unit);
        if (number && unit.Length > 0 && LengthUnits.Contains(unit))
            return true;

        return StartsWithMathFunction(value);
    }

    internal static bool IsPercentage(string value)
    {
        if (value is "0" or "-0")
            return true;

        if (value.EndsWith("%", StringComparison.Ordinal) &&
            double.TryParse(value.Substring(0, value.Length - 1), NumberStyles.Float, CultureInfo.InvariantCulture, out _))
            return true;

        return StartsWithMathFunction(value);
    }

    internal static bool IsNumber(string value)
    {
        if (value.Length == 0)
            return false;

        return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _) ||
               StartsWithMathFunction(value);
    }

    internal static bool IsPosition(string value)
    {
        var parts = SplitWhitespace(value);
        if (parts.Count is < 1 or > 4)
            return false;

        var nonKeyword = 0;
        foreach (var part in parts)
        {
            if (PositionKeywords.Contains(part) || part.Length == 0)
                continue;

            if (IsLength(part) || IsPercentage(part) || StartsWithFunction(part, "var"))
            {
                nonKeyword++;
                continue;
            }

            return false;
        }

        return nonKeyword <= 2;
    }

    internal static bool IsBackgroundSize(string value)
    {
        if (string.Equals(value, "cover", StringComparison.Ordinal) ||
            string.Equals(value, "contain", StringComparison.Ordinal))
            return true;

        var parts = SplitWhitespace(value);
        if (parts.Count is < 1 or > 2)
            return false;

        foreach (var part in parts)
        {
            if (string.Equals(part, "auto", StringComparison.Ordinal) ||
                IsLength(part) || IsPercentage(part) || StartsWithFunction(part, "var"))
                continue;

            return false;
        }

        return true;
    }

    internal static bool IsFamilyName(string value)
    {
        if (value.Length == 0 || char.IsDigit(value[0]))
            return false;

        var hasNonVariable = false;
        foreach (var part in value.Split(','))
        {
            var name = part.Trim().Trim('"', '\'');
            if (name.Length == 0)
                return false;

            if (!StartsWithFunction(name, "var"))
                hasNonVariable = true;
        }

        return hasNonVariable;
    }

    internal static bool IsGenericName(string value) => GenericFamilies.Contains(value.Trim().Trim('"', '\''));

    internal static bool IsLineWidth(string value) => IsLength(value) ||
        string.Equals(value, "thin", StringComparison.Ordinal) ||
        string.Equals(value, "medium", StringComparison.Ordinal) ||
        string.Equals(value, "thick", StringComparison.Ordinal);

    internal static bool IsImage(string value) =>
        StartsWithFunction(value, "url") ||
        StartsWithFunction(value, "element") ||
        StartsWithFunction(value, "image") ||
        StartsWithFunction(value, "image-set") ||
        StartsWithFunction(value, "cross-fade") ||
        value.IndexOf("gradient(", StringComparison.OrdinalIgnoreCase) >= 0;

    internal static bool IsMathFunction(string value) => StartsWithMathFunction(value);

    private static bool StartsWithMathFunction(string value)
    {
        var open = value.IndexOf('(');
        if (open <= 0)
            return false;

        var name = value.Substring(0, open).Trim();
        return MathFunctions.Contains(name);
    }

    private static bool StartsWithAnyColorFunction(string value)
    {
        var open = value.IndexOf('(');
        if (open <= 0)
            return false;

        return ColorFunctions.Contains(value.Substring(0, open).Trim());
    }

    private static bool StartsWithFunction(string value, string function)
    {
        if (!value.StartsWith(function, StringComparison.OrdinalIgnoreCase))
            return false;

        return value.Length > function.Length && value[function.Length] == '(';
    }

    private static bool ReadDimension(string value, out string unit)
    {
        unit = string.Empty;
        var index = 0;
        if (index < value.Length && (value[index] == '-' || value[index] == '+')) index++;

        var digits = 0;
        while (index < value.Length && char.IsDigit(value[index]))
        {
            index++;
            digits++;
        }

        if (index < value.Length && value[index] == '.')
        {
            index++;
            while (index < value.Length && char.IsDigit(value[index]))
            {
                index++;
                digits++;
            }
        }

        if (digits == 0 || index >= value.Length)
            return false;

        unit = value.Substring(index);
        return true;
    }

    private static bool IsTypeHint(string candidate)
    {
        if (candidate.Length == 0)
            return false;

        var first = candidate[0];
        if (!char.IsLetter(first) && first != '-')
            return false;

        foreach (var c in candidate)
            if (!char.IsLetterOrDigit(c) && c != '-' && c != '_')
                return false;

        return true;
    }

    private static bool HasForbidden(string inner) => CssSyntax.HasUnsafeValueCharacter(inner);

    private static bool IsIdentifierStart(char c) => char.IsLetter(c) || c is '-' or '_';

    private static bool IsIdentifierPart(char c) => char.IsLetterOrDigit(c) || c is '-' or '_';

    private static bool IsUrlFunction(string name) =>
        string.Equals(name, "url", StringComparison.OrdinalIgnoreCase) ||
        name.EndsWith("-url", StringComparison.OrdinalIgnoreCase) ||
        name.EndsWith("_url", StringComparison.OrdinalIgnoreCase);

    private static bool IsVariableFunction(string name) =>
        string.Equals(name, "var", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(name, "theme", StringComparison.OrdinalIgnoreCase);

    private static bool IsMathFunctionName(string name) => MathFunctions.Contains(name);

    private static int FindClosingParenthesis(string text, int open)
    {
        var depth = 0;
        var quote = '\0';
        for (var i = open; i < text.Length; i++)
        {
            var c = text[i];
            if (quote != '\0')
            {
                if (c == '\\')
                {
                    i++;
                    continue;
                }

                if (c == quote) quote = '\0';

                continue;
            }

            if (c is '"' or '\'')
            {
                quote = c;
                continue;
            }

            if (c == '\\')
            {
                i++;
                continue;
            }

            if (c == '(')
            {
                depth++;
            }
            else if (c == ')')
            {
                depth--;
                if (depth == 0)
                    return i;
            }
        }

        return -1;
    }

    private static string PreserveUrl(string arguments)
    {
        var builder = new StringBuilder(arguments.Length);
        for (var i = 0; i < arguments.Length; i++)
        {
            if (arguments[i] == '\\' && i + 1 < arguments.Length && arguments[i + 1] == '_')
            {
                builder.Append('_');
                i++;
                continue;
            }

            builder.Append(arguments[i]);
        }

        return builder.ToString();
    }

    private static string PreserveFirstArgument(string argument)
    {
        var builder = new StringBuilder(argument.Length);
        for (var i = 0; i < argument.Length; i++)
        {
            if (argument[i] == '\\' && i + 1 < argument.Length && argument[i + 1] == '_')
            {
                builder.Append('_');
                i++;
                continue;
            }

            builder.Append(argument[i]);
        }

        return builder.ToString();
    }

    /// <summary>
    /// Adds the spaces CSS requires around binary <c>+</c> and <c>-</c> inside math functions.
    /// Unary signs, exponents and quoted strings are left alone; <c>*</c> and <c>/</c> stay tight.
    /// </summary>
    private static string AddMathSpacing(string value)
    {
        var builder = new StringBuilder(value.Length + 8);
        var quote = '\0';
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (quote != '\0')
            {
                builder.Append(c);
                if (c == '\\' && i + 1 < value.Length)
                {
                    builder.Append(value[++i]);
                }
                else if (c == quote)
                {
                    quote = '\0';
                }

                continue;
            }

            if (c is '"' or '\'')
            {
                quote = c;
                builder.Append(c);
                continue;
            }

            if (c is not ('+' or '-'))
            {
                builder.Append(c);
                continue;
            }

            if (!IsBinaryOperator(value, i))
            {
                builder.Append(c);
                continue;
            }

            TrimTrailingSpaces(builder);
            if (builder.Length > 0) builder.Append(' ');
            builder.Append(c).Append(' ');
            while (i + 1 < value.Length && char.IsWhiteSpace(value[i + 1])) i++;
        }

        return builder.ToString();
    }

    private static bool IsBinaryOperator(string value, int index)
    {
        var previous = index - 1;
        while (previous >= 0 && char.IsWhiteSpace(value[previous])) previous--;
        if (previous < 0)
            return false;

        var before = value[previous];
        if (before is '(' or ',' or '+' or '-' or '*' or '/')
            return false;

        var next = index + 1;
        while (next < value.Length && char.IsWhiteSpace(value[next])) next++;
        if (next >= value.Length)
            return false;

        var after = value[next];
        if (after is ')' or ',' or '+' or '*' or '/' or '%')
            return false;

        // Only a sign glued to the previous token needs a closer look; a spaced sign after an
        // operand (or anything after a closing parenthesis) is already an operator.
        if (previous != index - 1 || before == ')')
            return true;

        // A dash inside an identifier (--header-height, safe-area-inset-top) is part of the name.
        var wordStart = previous;
        while (wordStart > 0 && IsMathWordPart(value[wordStart - 1])) wordStart--;
        if (!StartsNumericWord(value, wordStart))
            return false;

        // Exponents such as 1e-3 are not binary subtraction.
        if (before is 'e' or 'E' && previous > 0 && char.IsDigit(value[previous - 1]) &&
            index + 1 < value.Length && char.IsDigit(value[index + 1]))
            return false;

        return true;
    }

    private static bool IsMathWordPart(char c) => char.IsLetterOrDigit(c) || c is '.' or '%' or '-' or '_';

    /// <summary>True when the word is a number or dimension (100vh, -1px, .5rem) rather than an identifier.</summary>
    private static bool StartsNumericWord(string value, int start)
    {
        var first = value[start];
        if (char.IsDigit(first) || first == '.')
            return true;

        if (first is not ('-' or '+') || start + 1 >= value.Length)
            return false;

        var second = value[start + 1];
        return char.IsDigit(second) || second == '.';
    }

    private static void TrimTrailingSpaces(StringBuilder builder)
    {
        while (builder.Length > 0 && builder[builder.Length - 1] == ' ')
            builder.Length--;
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
}
