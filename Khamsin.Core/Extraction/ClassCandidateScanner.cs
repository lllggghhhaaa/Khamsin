namespace Khamsin.Extraction;

/// <summary>
/// Permissive, Tailwind-style content scan for development hot reload. Unlike the generator it does
/// not understand Razor or C#: it splits any text into candidate tokens and keeps those the engine
/// can parse. The result is a superset of the classes a file renders (prose words such as
/// <c>block</c> qualify too), which is harmless for a development stylesheet: a rule only matters
/// when an element carries its class.
/// </summary>
public static class ClassCandidateScanner
{
    /// <summary>Returns the distinct tokens in <paramref name="text"/> that parse as utilities.</summary>
    public static HashSet<string> Scan(string? text, KhamsinEngine engine)
    {
        if (engine is null)
            throw new ArgumentNullException(nameof(engine));

        var classes = new HashSet<string>(StringComparer.Ordinal);
        if (string.IsNullOrEmpty(text))
            return classes;

        var rejected = new HashSet<string>(StringComparer.Ordinal);
        foreach (var candidate in Candidates(text!))
        {
            if (classes.Contains(candidate) || rejected.Contains(candidate))
                continue;

            if (engine.TryParse(candidate, out _, out _))
                classes.Add(candidate);
            else
                rejected.Add(candidate);
        }

        return classes;
    }

    /// <summary>
    /// Splits on whitespace, quotes and braces, which never occur inside a class name, then offers
    /// each piece with surrounding Razor or C# punctuation trimmed as an extra candidate: in
    /// <c>@(open ? "flex" : "hidden")</c> the pieces are already clean, while
    /// <c>Kx.When(x,"p-2",</c> needs no trimming because quotes split it.
    /// </summary>
    public static IEnumerable<string> Candidates(string text)
    {
        if (text is null)
            throw new ArgumentNullException(nameof(text));

        var start = -1;
        for (var i = 0; i <= text.Length; i++)
        {
            if (i < text.Length && !IsSeparator(text[i]))
            {
                if (start < 0) start = i;
                continue;
            }

            if (start < 0)
                continue;

            var length = i - start;
            start = -1;

            // Class tokens are short; very long runs are minified code or data.
            if (length > 256)
                continue;

            var token = text.Substring(i - length, length);
            yield return token;

            var trimmed = Trim(token);
            if (trimmed.Length > 0 && !string.Equals(trimmed, token, StringComparison.Ordinal))
                yield return trimmed;
        }
    }

    private static bool IsSeparator(char c)
        => char.IsWhiteSpace(c) || c is '"' or '\'' or '`' or '{' or '}' or ';' or '\\';

    /// <summary>Strips Razor transitions and expression punctuation around a token.</summary>
    private static string Trim(string token)
    {
        var start = 0;
        var end = token.Length;

        while (start < end && token[start] is '@' or '(' or ',' or '=' or '>' or '+')
            start++;

        // A trailing ')' may belong to the class (w-(--panel)), so drop it only while unbalanced.
        while (end > start)
        {
            var last = token[end - 1];
            if (last is ',' or '.' or '+' or '<' or ':' && end - start > 1)
            {
                end--;
                continue;
            }

            if (last == ')' && Balance(token, start, end) < 0)
            {
                end--;
                continue;
            }

            break;
        }

        return token.Substring(start, end - start);
    }

    private static int Balance(string token, int start, int end)
    {
        var depth = 0;
        for (var i = start; i < end; i++)
        {
            if (token[i] == '(') depth++;
            else if (token[i] == ')') depth--;
        }

        return depth;
    }
}
