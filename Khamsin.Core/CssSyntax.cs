namespace Khamsin;

/// <summary>
/// Structural scanning for class tokens, arbitrary values and declaration text. Delimiters are
/// matched with a stack, so crossed pairs such as <c>([)]</c> are rejected instead of merely being
/// counted. Quotes and backslash escapes hide delimiters and separators from the scan.
/// </summary>
internal static class CssSyntax
{
    internal static bool IsBalanced(string text) => Scan(text, null, null);

    /// <summary>
    /// Splits on a top-level separator. Returns <c>null</c> when delimiters cross, a quote is left
    /// open or the input ends inside a delimiter.
    /// </summary>
    internal static List<string>? SplitTopLevel(string text, char separator)
    {
        var parts = new List<string>();
        if (!Scan(text, separator, parts))
            return null;

        return parts;
    }

    /// <summary>Finds the first separator outside delimiters, quotes and escapes.</summary>
    internal static int IndexOfTopLevel(string text, char separator)
    {
        var index = -1;
        Scan(text, separator, null, position => index = position);
        return index;
    }

    /// <summary>Finds the last separator outside delimiters, quotes and escapes.</summary>
    internal static int LastIndexOfTopLevel(string text, char separator)
    {
        var index = -1;
        Scan(text, separator, null, position => index = position);
        return index;
    }

    /// <summary>
    /// True when every character is legal outside strings and the delimiter pairs are balanced.
    /// The forbidden set is structural CSS punctuation that cannot appear in a selector fragment.
    /// </summary>
    internal static bool IsSafeFragment(string fragment)
    {
        if (fragment.Length == 0)
            return false;

        var stack = new Stack<char>();
        var quote = '\0';
        for (var i = 0; i < fragment.Length; i++)
        {
            var c = fragment[i];
            if (quote != '\0')
            {
                if (c == '\\')
                {
                    if (++i >= fragment.Length)
                        return false;

                    continue;
                }

                if (c == quote)
                    quote = '\0';

                continue;
            }

            if (c is '"' or '\'')
            {
                quote = c;
                continue;
            }

            if (c == '\\')
            {
                if (++i >= fragment.Length)
                    return false;

                continue;
            }

            if (c is '{' or '}' or ';' or '\r' or '\n')
                return false;

            if (c is '(' or '[' or '{')
            {
                stack.Push(c == '(' ? ')' : c == '[' ? ']' : '}');
                continue;
            }

            if (c is ')' or ']' or '}')
            {
                if (stack.Count == 0 || stack.Pop() != c)
                    return false;
            }
        }

        return quote == '\0' && stack.Count == 0 &&
               fragment.IndexOf("/*", StringComparison.Ordinal) < 0;
    }

    private static bool Scan(
        string text,
        char? separator,
        List<string>? parts,
        Action<int>? onSeparator = null)
    {
        var stack = new Stack<char>();
        var quote = '\0';
        var start = 0;

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quote != '\0')
            {
                if (c == '\\')
                {
                    if (++i >= text.Length)
                        return false;

                    continue;
                }

                if (c == quote)
                    quote = '\0';

                continue;
            }

            if (c is '"' or '\'')
            {
                quote = c;
                continue;
            }

            if (c == '\\')
            {
                if (++i >= text.Length)
                    return false;

                continue;
            }

            if (c is '(' or '[' or '{')
            {
                stack.Push(c == '(' ? ')' : c == '[' ? ']' : '}');
                continue;
            }

            if (c is ')' or ']' or '}')
            {
                if (stack.Count == 0 || stack.Pop() != c)
                    return false;

                continue;
            }

            if (separator is null || c != separator.Value || stack.Count != 0)
                continue;

            onSeparator?.Invoke(i);
            if (parts is not null)
            {
                parts.Add(text.Substring(start, i - start));
                start = i + 1;
            }
        }

        if (quote != '\0' || stack.Count != 0)
            return false;

        parts?.Add(text.Substring(start));
        return true;
    }
}
