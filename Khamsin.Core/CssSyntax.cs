using System.Text;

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

    /// <summary>
    /// True when an arbitrary value could end its declaration or rule: a newline, a comment, a
    /// brace outside a string, or a semicolon outside a string or <c>url()</c>. Data URIs such as
    /// <c>url('data:image/svg+xml;utf8,…')</c> keep their semicolons.
    /// </summary>
    internal static bool HasUnsafeValueCharacter(string value)
    {
        if (value.IndexOf("/*", StringComparison.Ordinal) >= 0)
            return true;

        var quote = '\0';
        var depth = 0;
        var urlDepth = -1;
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (c is '\r' or '\n')
                return true;

            if (quote != '\0')
            {
                if (c == '\\')
                    i++;
                else if (c == quote)
                    quote = '\0';

                continue;
            }

            switch (c)
            {
                case '\\':
                    i++;
                    break;
                case '"' or '\'':
                    quote = c;
                    break;
                case '(':
                    if (urlDepth < 0 && i >= 3 && string.Compare(value, i - 3, "url", 0, 3, StringComparison.OrdinalIgnoreCase) == 0)
                        urlDepth = depth;
                    depth++;
                    break;
                case ')':
                    depth--;
                    if (depth == urlDepth)
                        urlDepth = -1;
                    break;
                case '{' or '}':
                    return true;
                case ';' when urlDepth < 0:
                    return true;
            }
        }

        return quote != '\0';
    }

    /// <summary>Finds the first separator outside delimiters, quotes and escapes.</summary>
    internal static int IndexOfTopLevel(string text, char separator) => IndexOfTopLevel(text, separator, 0);

    /// <summary>Finds the first separator at or after <paramref name="start"/>.</summary>
    internal static int IndexOfTopLevel(string text, char separator, int start)
    {
        var index = -1;
        Scan(text, separator, null, position => index = position, start, stopAtFirstSeparator: true);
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
    /// Removes <c>/* ... */</c> comments while keeping their newlines, so later positions still
    /// report the source line. Returns the text up to the first unterminated comment or string and
    /// reports where it started in <paramref name="unterminatedAt"/> (<c>-1</c> when the sheet is
    /// well formed). A <c>//</c> sequence is not a comment: it is legal inside <c>url()</c> values.
    /// </summary>
    internal static string StripComments(string text, out int unterminatedAt)
    {
        unterminatedAt = -1;
        var builder = new StringBuilder(text.Length);
        var position = 0;
        while (position < text.Length)
        {
            var c = text[position];
            if (c == '/' && position + 1 < text.Length && text[position + 1] == '*')
            {
                var end = text.IndexOf("*/", position + 2, StringComparison.Ordinal);
                if (end < 0)
                {
                    unterminatedAt = position;
                    return builder.ToString();
                }

                for (var i = position; i < end + 2; i++)
                    if (text[i] == '\n')
                        builder.Append('\n');

                position = end + 2;
                continue;
            }

            if (c is '"' or '\'')
            {
                var quoteStart = position;
                builder.Append(c);
                position++;
                var closed = false;
                while (position < text.Length)
                {
                    var current = text[position];
                    if (current == c)
                    {
                        closed = true;
                        builder.Append(c);
                        position++;
                        break;
                    }

                    builder.Append(current);
                    position++;
                    if (current == '\\' && position < text.Length)
                    {
                        builder.Append(text[position]);
                        position++;
                    }
                }

                if (!closed)
                {
                    unterminatedAt = quoteStart;
                    return builder.ToString();
                }

                continue;
            }

            builder.Append(c);
            position++;
        }

        return builder.ToString();
    }

    /// <summary>The 1-based line of <paramref name="position"/>; <paramref name="firstLine"/> is the
    /// line the text itself starts on.</summary>
    internal static int LineAt(string text, int position, int firstLine = 1)
    {
        var line = firstLine;
        var limit = Math.Min(position, text.Length);
        for (var i = 0; i < limit; i++)
            if (text[i] == '\n')
                line++;

        return line;
    }

    /// <summary>
    /// Reads the block that starts at <paramref name="open"/>. Returns false when the text has no
    /// <c>{</c> there or the block is never closed.
    /// </summary>
    internal static bool TryReadBraces(string text, int open, out string body, out int end)
    {
        body = string.Empty;
        end = open;
        if (open < 0 || open >= text.Length || text[open] != '{')
            return false;

        var close = MatchingDelimiter(text, open);
        if (close < 0)
            return false;

        body = text.Substring(open + 1, close - open - 1);
        end = close + 1;
        return true;
    }

    /// <summary>Reads the parentheses that start at <paramref name="open"/>.</summary>
    internal static bool TryReadParenthesized(string text, int open, out string inner)
    {
        inner = string.Empty;
        if (open < 0 || open >= text.Length || text[open] != '(')
            return false;

        var close = MatchingDelimiter(text, open);
        if (close < 0)
            return false;

        inner = text.Substring(open + 1, close - open - 1);
        return true;
    }

    /// <summary>Index of the closing delimiter that matches <paramref name="open"/>, or <c>-1</c>
    /// when it is missing, when a different pair closes out of order, or when a quote is left open.</summary>
    internal static int MatchingDelimiter(string text, int open)
    {
        if (open < 0 || open >= text.Length || CloserFor(text[open]) == '\0')
            return -1;

        var stack = new Stack<char>();
        var quote = '\0';
        for (var i = open; i < text.Length; i++)
        {
            var c = text[i];
            if (quote != '\0')
            {
                if (c == '\\')
                {
                    if (++i >= text.Length)
                        return -1;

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
                    return -1;

                continue;
            }

            if (CloserFor(c) != '\0')
            {
                stack.Push(CloserFor(c));
                continue;
            }

            if (c is ')' or ']' or '}')
            {
                if (stack.Count == 0 || stack.Pop() != c)
                    return -1;

                if (stack.Count == 0)
                    return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// Finds the first <c>{</c> that opens a block: outside strings, escapes and other delimiters.
    /// Returns <c>-1</c> when the pairs cross or the scan finds no opener.
    /// </summary>
    internal static int FindTopLevelOpener(string text, int start)
    {
        var stack = new Stack<char>();
        var quote = '\0';
        for (var i = Math.Max(start, 0); i < text.Length; i++)
        {
            var c = text[i];
            if (quote != '\0')
            {
                if (c == '\\')
                {
                    if (++i >= text.Length)
                        return -1;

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
                    return -1;

                continue;
            }

            if (c == '{')
            {
                if (stack.Count == 0)
                    return i;

                stack.Push('}');
                continue;
            }

            if (c is '(' or '[')
            {
                stack.Push(CloserFor(c));
                continue;
            }

            if (c is ')' or ']' or '}')
            {
                if (stack.Count == 0 || stack.Pop() != c)
                    return -1;
            }
        }

        return -1;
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

    private static char CloserFor(char opener) => opener switch
    {
        '(' => ')',
        '[' => ']',
        '{' => '}',
        _ => '\0',
    };

    private static bool Scan(
        string text,
        char? separator,
        List<string>? parts,
        Action<int>? onSeparator = null,
        int start = 0,
        bool stopAtFirstSeparator = false)
    {
        var stack = new Stack<char>();
        var quote = '\0';
        var segmentStart = start;

        for (var i = start; i < text.Length; i++)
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
                parts.Add(text.Substring(segmentStart, i - segmentStart));
                segmentStart = i + 1;
            }

            if (stopAtFirstSeparator)
                break;
        }

        if (quote != '\0' || stack.Count != 0)
            return false;

        parts?.Add(text.Substring(segmentStart));
        return true;
    }
}
