using System.Text;
using Khamsin.Extraction;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Khamsin.Generators;

/// <summary>
/// Extracts class literals from Razor <c>@code</c>/<c>@functions</c> blocks. The manifest generator
/// runs before Razor's source generator, so the C# those directives produce is never part of the
/// compilation it sees. Parsing the block text here restores the <c>Cn</c>, <c>Kx</c> and
/// <c>[KhamsinClasses]</c> class sets that code-behind extraction gets from Roslyn semantics.
/// </summary>
internal static class RazorCodeScanner
{
    /// <summary>Wraps block contents in a class so member declarations parse without a project.</summary>
    private const string WrapperPrefix = "internal class __KhamsinRazorCode\n{\n";

    private const string WrapperSuffix = "\n}";

    private static readonly CSharpParseOptions ParseOptions =
        CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest);

    /// <summary>
    /// Returns the utility tokens in source order. A token is contributed at most once for the same
    /// offset, so nested <c>Cn</c> calls and the owning declaration do not duplicate work.
    /// </summary>
    internal static IReadOnlyList<RazorClassLiteral> Scan(string text)
    {
        var literals = new List<RazorClassLiteral>();
        if (text.IndexOf("@code", StringComparison.Ordinal) < 0 &&
            text.IndexOf("@functions", StringComparison.Ordinal) < 0)
            return literals;

        var blocks = FindCodeBlocks(text);
        if (blocks.Count == 0)
            return literals;

        var parsed = new List<ParsedBlock>(blocks.Count);
        foreach (var block in blocks)
        {
            var content = text.Substring(block.Start, block.Length);
            var tree = CSharpSyntaxTree.ParseText(
                WrapperPrefix + content + WrapperSuffix,
                ParseOptions,
                path: "__KhamsinRazorCode.g.cs",
                encoding: Encoding.UTF8);

            parsed.Add(new ParsedBlock(tree.GetCompilationUnitRoot(), block.Start));
        }

        var scope = MemberScope.Build(parsed);
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var block in parsed)
        {
            CollectComposers(block, scope, literals, seen);
            CollectAnnotatedMembers(block, scope, literals, seen);
        }

        return literals;
    }

    /// <summary>
    /// Finds <c>@code { ... }</c> and <c>@functions { ... }</c> bodies. Razor and HTML comments are
    /// blanked first so commented-out directives cannot contribute; the C#-aware brace matcher
    /// ignores braces in strings, characters and comments.
    /// </summary>
    private static List<(int Start, int Length)> FindCodeBlocks(string text)
    {
        var blocks = new List<(int Start, int Length)>();
        var blanked = BlankComments(text);
        var index = 0;

        while (index < blanked.Length)
        {
            var code = IndexOfDirective(blanked, "@code", index);
            var functions = IndexOfDirective(blanked, "@functions", index);

            string directive;
            int at;
            if (functions >= 0 && (code < 0 || functions < code))
            {
                directive = "@functions";
                at = functions;
            }
            else if (code >= 0)
            {
                directive = "@code";
                at = code;
            }
            else
            {
                break;
            }

            var cursor = at + directive.Length;
            while (cursor < blanked.Length && char.IsWhiteSpace(blanked[cursor]))
                cursor++;

            if (cursor >= blanked.Length || blanked[cursor] != '{')
            {
                index = at + directive.Length;
                continue;
            }

            var close = FindMatchingBrace(text, cursor);
            if (close < 0)
            {
                index = at + directive.Length;
                continue;
            }

            blocks.Add((cursor + 1, close - cursor - 1));
            index = close + 1;
        }

        return blocks;
    }

    private static int IndexOfDirective(string text, string directive, int start)
    {
        var index = start;
        while (index < text.Length)
        {
            var at = text.IndexOf(directive, index, StringComparison.Ordinal);
            if (at < 0)
                return -1;

            var before = at > 0 ? text[at - 1] : '\0';
            var after = at + directive.Length < text.Length ? text[at + directive.Length] : '\0';
            if (before != '@' && !IsIdentifierChar(before) && !IsIdentifierChar(after))
                return at;

            index = at + directive.Length;
        }

        return -1;
    }

    private static string BlankComments(string text)
    {
        var chars = text.ToCharArray();
        var index = 0;
        while (index < chars.Length - 1)
        {
            if (chars[index] == '@' && chars[index + 1] == '*')
            {
                var end = text.IndexOf("*@", index + 2, StringComparison.Ordinal);
                end = end < 0 ? text.Length : end + 2;
                for (var i = index; i < end; i++)
                    Blank(chars, i);

                index = end;
                continue;
            }

            if (index < chars.Length - 3 &&
                chars[index] == '<' &&
                chars[index + 1] == '!' &&
                chars[index + 2] == '-' &&
                chars[index + 3] == '-')
            {
                var end = text.IndexOf("-->", index + 4, StringComparison.Ordinal);
                end = end < 0 ? text.Length : end + 3;
                for (var i = index; i < end; i++)
                    Blank(chars, i);

                index = end;
                continue;
            }

            index++;
        }

        return new string(chars);
    }

    private static void Blank(char[] chars, int index)
    {
        if (chars[index] != '\r' && chars[index] != '\n')
            chars[index] = ' ';
    }

    private static bool IsIdentifierChar(char c) => char.IsLetterOrDigit(c) || c is '_' or '.';

    /// <summary>
    /// Returns the index of the <c>}</c> matching the <c>{</c> at <paramref name="openIndex"/>, or
    /// <c>-1</c> when the block is unterminated. Braces inside strings stay opaque; braces inside
    /// interpolation holes are code and are matched recursively.
    /// </summary>
    private static int FindMatchingBrace(string text, int openIndex)
    {
        var depth = 1;
        var index = openIndex + 1;

        while (index < text.Length)
        {
            var c = text[index];

            if (c == '/' && index + 1 < text.Length)
            {
                if (text[index + 1] == '/')
                {
                    index = SkipLineComment(text, index + 2);
                    continue;
                }

                if (text[index + 1] == '*')
                {
                    index = SkipBlockComment(text, index + 2);
                    continue;
                }
            }

            if (c == '\'')
            {
                index = SkipCharLiteral(text, index);
                continue;
            }

            if (c == '"')
            {
                index = SkipStringLiteral(text, index, interpolated: false, verbatim: false);
                continue;
            }

            if (c is '$' or '@' && TrySkipPrefixedString(text, index, out var next))
            {
                index = next;
                continue;
            }

            if (c == '{')
            {
                depth++;
            }
            else if (c == '}')
            {
                depth--;
                if (depth == 0)
                    return index;
            }

            index++;
        }

        return -1;
    }

    private static bool TrySkipPrefixedString(string text, int index, out int next)
    {
        next = index;
        var cursor = index;
        var interpolated = false;
        var verbatim = false;

        while (cursor < text.Length && (text[cursor] == '$' || text[cursor] == '@'))
        {
            if (text[cursor] == '$')
            {
                interpolated = true;
            }
            else
            {
                if (verbatim)
                    return false;

                verbatim = true;
            }

            cursor++;
        }

        if (cursor >= text.Length || text[cursor] != '"')
            return false;

        next = SkipStringLiteral(text, cursor, interpolated, verbatim);
        return true;
    }

    private static int SkipStringLiteral(string text, int quoteIndex, bool interpolated, bool verbatim)
    {
        var quoteCount = 0;
        while (quoteIndex + quoteCount < text.Length && text[quoteIndex + quoteCount] == '"')
            quoteCount++;

        if (quoteCount >= 3)
            return SkipRawString(text, quoteIndex, quoteCount);

        var cursor = quoteIndex + 1;
        while (cursor < text.Length)
        {
            var c = text[cursor];

            if (verbatim)
            {
                if (c == '"')
                {
                    if (cursor + 1 < text.Length && text[cursor + 1] == '"')
                    {
                        cursor += 2;
                        continue;
                    }

                    return cursor + 1;
                }
            }
            else
            {
                if (c == '\\')
                {
                    cursor += 2;
                    continue;
                }

                if (c == '"')
                    return cursor + 1;
            }

            if (interpolated)
            {
                if (c == '{')
                {
                    if (cursor + 1 < text.Length && text[cursor + 1] == '{')
                    {
                        cursor += 2;
                        continue;
                    }

                    var close = FindMatchingBrace(text, cursor);
                    if (close < 0)
                        return text.Length;

                    cursor = close + 1;
                    continue;
                }

                if (c == '}' && cursor + 1 < text.Length && text[cursor + 1] == '}')
                {
                    cursor += 2;
                    continue;
                }
            }

            cursor++;
        }

        return text.Length;
    }

    private static int SkipRawString(string text, int start, int quoteCount)
    {
        var cursor = start + quoteCount;
        while (cursor < text.Length)
        {
            if (text[cursor] != '"')
            {
                cursor++;
                continue;
            }

            var run = 0;
            while (cursor + run < text.Length && text[cursor + run] == '"')
                run++;

            if (run >= quoteCount)
                return cursor + run;

            cursor += run;
        }

        return text.Length;
    }

    private static int SkipLineComment(string text, int index)
    {
        while (index < text.Length && text[index] != '\n')
            index++;

        return index < text.Length ? index + 1 : index;
    }

    private static int SkipBlockComment(string text, int index)
    {
        var end = text.IndexOf("*/", index, StringComparison.Ordinal);
        return end < 0 ? text.Length : end + 2;
    }

    private static int SkipCharLiteral(string text, int index)
    {
        var cursor = index + 1;
        while (cursor < text.Length)
        {
            if (text[cursor] == '\\')
            {
                cursor += 2;
                continue;
            }

            if (text[cursor] == '\'')
                return cursor + 1;

            if (text[cursor] == '\n')
                return cursor;

            cursor++;
        }

        return text.Length;
    }

    private static void CollectComposers(
        ParsedBlock block,
        MemberScope scope,
        List<RazorClassLiteral> literals,
        HashSet<string> seen)
    {
        foreach (var invocation in block.Root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (CnSyntax.IsCandidate(invocation))
            {
                foreach (var argument in invocation.ArgumentList.Arguments)
                    CollectCnArgument(block, argument.Expression, scope, literals, seen, 0);

                continue;
            }

            if (!KxSyntax.IsCandidate(invocation) ||
                invocation.Expression is not MemberAccessExpressionSyntax access)
            {
                continue;
            }

            var name = access.Name.Identifier.ValueText;
            var arguments = invocation.ArgumentList.Arguments;
            for (var i = 1; i < arguments.Count; i++)
            {
                var expression = arguments[i].Expression;
                if (string.Equals(name, "When", StringComparison.Ordinal))
                {
                    AddLiteral(block, expression, literals, seen);
                    continue;
                }

                if (expression is not TupleExpressionSyntax tuple)
                {
                    AddLiteral(block, expression, literals, seen);
                    continue;
                }

                for (var element = 1; element < tuple.Arguments.Count; element++)
                    AddLiteral(block, tuple.Arguments[element].Expression, literals, seen);
            }
        }
    }

    /// <summary>
    /// Mirrors <c>CnSyntax.Visit</c> without a semantic model. Anything that cannot be shown to be a
    /// closed literal is skipped rather than reported: the Razor analyzer cannot see this code, so a
    /// false diagnostic would be worse than a missing class.
    /// </summary>
    private static void CollectCnArgument(
        ParsedBlock block,
        ExpressionSyntax expression,
        MemberScope scope,
        List<RazorClassLiteral> literals,
        HashSet<string> seen,
        int depth)
    {
        if (depth > 16)
            return;

        switch (expression)
        {
            case LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.StringLiteralExpression):
                AddClassTokens(block, literal.Token.ValueText, literal.SpanStart, literals, seen);
                return;

            case LiteralExpressionSyntax nullLiteral when nullLiteral.IsKind(SyntaxKind.NullLiteralExpression):
                return;

            case ConditionalExpressionSyntax conditional:
                CollectCnArgument(block, conditional.WhenTrue, scope, literals, seen, depth + 1);
                CollectCnArgument(block, conditional.WhenFalse, scope, literals, seen, depth + 1);
                return;

            case BinaryExpressionSyntax add when add.IsKind(SyntaxKind.AddExpression):
                CollectCnArgument(block, add.Left, scope, literals, seen, depth + 1);
                CollectCnArgument(block, add.Right, scope, literals, seen, depth + 1);
                return;

            case BinaryExpressionSyntax coalesce when coalesce.IsKind(SyntaxKind.CoalesceExpression):
                CollectCnArgument(block, coalesce.Left, scope, literals, seen, depth + 1);
                CollectCnArgument(block, coalesce.Right, scope, literals, seen, depth + 1);
                return;

            case TupleExpressionSyntax tuple:
                foreach (var argument in tuple.Arguments)
                    CollectCnArgument(block, argument.Expression, scope, literals, seen, depth + 1);

                return;

            case CollectionExpressionSyntax collection:
                foreach (var element in collection.Elements)
                {
                    if (element is ExpressionElementSyntax expressionElement)
                        CollectCnArgument(block, expressionElement.Expression, scope, literals, seen, depth + 1);
                    else if (element is SpreadElementSyntax spread)
                        CollectCnArgument(block, spread.Expression, scope, literals, seen, depth + 1);
                }

                return;

            case ObjectCreationExpressionSyntax { Initializer: not null } creation:
                foreach (var item in creation.Initializer.Expressions)
                    CollectCnArgument(block, item, scope, literals, seen, depth + 1);

                return;

            case ImplicitObjectCreationExpressionSyntax { Initializer: not null } implicitCreation:
                foreach (var item in implicitCreation.Initializer.Expressions)
                    CollectCnArgument(block, item, scope, literals, seen, depth + 1);

                return;

            case InvocationExpressionSyntax nested when CnSyntax.IsCandidate(nested):
                foreach (var argument in nested.ArgumentList.Arguments)
                    CollectCnArgument(block, argument.Expression, scope, literals, seen, depth + 1);

                return;

            case InterpolatedStringExpressionSyntax interpolated:
                AddEvaluated(block, interpolated, interpolated.SpanStart, scope, literals, seen);
                return;

            case IdentifierNameSyntax:
            case MemberAccessExpressionSyntax:
            {
                var name = ReferencedName(expression);
                if (name is null || !scope.TryGetConst(name, out var member))
                    return;

                AddEvaluated(block, member.Expression, expression.SpanStart, scope, literals, seen, name, member);
                return;
            }
        }
    }

    private static void CollectAnnotatedMembers(
        ParsedBlock block,
        MemberScope scope,
        List<RazorClassLiteral> literals,
        HashSet<string> seen)
    {
        var wrapper = block.WrapperClass;
        if (wrapper is null)
            return;

        foreach (var member in wrapper.Members)
        {
            switch (member)
            {
                case FieldDeclarationSyntax field when HasKhamsinClassesAttribute(field.AttributeLists):
                    foreach (var variable in field.Declaration.Variables)
                    {
                        if (variable.Initializer?.Value is not { } expression)
                            continue;

                        var name = variable.Identifier.ValueText;
                        if (!scope.TryGet(name, out var declaration))
                            continue;

                        AddEvaluated(block, expression, variable.SpanStart, scope, literals, seen, name, declaration);
                    }

                    break;

                case PropertyDeclarationSyntax property when HasKhamsinClassesAttribute(property.AttributeLists):
                {
                    var name = property.Identifier.ValueText;
                    if (!scope.TryGet(name, out var declaration))
                        break;

                    AddEvaluated(block, declaration.Expression, property.SpanStart, scope, literals, seen, name, declaration);
                    break;
                }
            }
        }
    }

    private static void AddLiteral(
        ParsedBlock block,
        ExpressionSyntax expression,
        List<RazorClassLiteral> literals,
        HashSet<string> seen)
    {
        if (expression is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression))
            AddClassTokens(block, literal.Token.ValueText, literal.SpanStart, literals, seen);
    }

    private static void AddEvaluated(
        ParsedBlock block,
        ExpressionSyntax expression,
        int offset,
        MemberScope scope,
        List<RazorClassLiteral> literals,
        HashSet<string> seen,
        string? memberName = null,
        Member? member = null)
    {
        var evaluator = new Evaluator(scope);
        var values = new List<string>();
        var success = memberName is null || member is null
            ? evaluator.TryEvaluate(expression, values)
            : evaluator.TryEvaluateMember(memberName, member, values);

        if (!success)
            return;

        foreach (var value in values)
            AddClassTokens(block, value, offset, literals, seen);
    }

    private static void AddClassTokens(
        ParsedBlock block,
        string value,
        int wrappedOffset,
        List<RazorClassLiteral> literals,
        HashSet<string> seen)
    {
        var offset = block.ContentStart + wrappedOffset - WrapperPrefix.Length;
        if (offset < 0)
            return;

        var index = 0;
        while (index < value.Length)
        {
            while (index < value.Length && char.IsWhiteSpace(value[index]))
                index++;                   

            var start = index;
            while (index < value.Length && !char.IsWhiteSpace(value[index]))
                index++;

            if (index == start)
                continue;

            var token = value.Substring(start, index - start);
            if (seen.Add($"{offset + start}:{token}"))
                literals.Add(new RazorClassLiteral(token, offset + start, 0));
        }
    }

    private static bool HasKhamsinClassesAttribute(SyntaxList<AttributeListSyntax> lists)
    {
        foreach (var list in lists)
        foreach (var attribute in list.Attributes)
        {
            var name = attribute.Name.ToString();
            var separator = name.LastIndexOf('.');
            if (separator >= 0)
                name = name.Substring(separator + 1);

            if (string.Equals(name, "KhamsinClasses", StringComparison.Ordinal) ||
                string.Equals(name, "KhamsinClassesAttribute", StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    private static string? ReferencedName(ExpressionSyntax expression)
    {
        switch (expression)
        {
            case IdentifierNameSyntax identifier:
                return identifier.Identifier.ValueText;

            case MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } access:
                return access.Name.Identifier.ValueText;

            default:
                return null;
        }
    }

    private static bool TryGetPropertyExpression(PropertyDeclarationSyntax property, out ExpressionSyntax expression)
    {
        if (property.Initializer is not null)
        {
            expression = property.Initializer.Value;
            return true;
        }

        if (property.ExpressionBody is not null)
        {
            expression = property.ExpressionBody.Expression;
            return true;
        }

        var getter = property.AccessorList?.Accessors
            .FirstOrDefault(accessor => accessor.IsKind(SyntaxKind.GetAccessorDeclaration));

        if (getter?.ExpressionBody is not null)
        {
            expression = getter.ExpressionBody.Expression;
            return true;
        }

        if (getter?.Body is { Statements.Count: 1 } body &&
            body.Statements[0] is ReturnStatementSyntax { Expression: { } returned })
        {
            expression = returned;
            return true;
        }

        expression = null!;
        return false;
    }

    private sealed class ParsedBlock
    {
        internal ParsedBlock(CompilationUnitSyntax root, int contentStart)
        {
            Root = root;
            ContentStart = contentStart;
            WrapperClass = root.Members.OfType<ClassDeclarationSyntax>().FirstOrDefault();
        }

        internal CompilationUnitSyntax Root { get; }

        internal int ContentStart { get; }

        internal ClassDeclarationSyntax? WrapperClass { get; }
    }

    private sealed class Member
    {
        internal Member(ExpressionSyntax expression, bool isConst, bool annotated)
        {
            Expression = expression;
            IsConst = isConst;
            Annotated = annotated;
        }

        internal ExpressionSyntax Expression { get; }

        internal bool IsConst { get; }

        internal bool Annotated { get; }
    }

    private sealed class MemberScope
    {
        private readonly Dictionary<string, Member> _members = new(StringComparer.Ordinal);

        internal static MemberScope Build(IEnumerable<ParsedBlock> blocks)
        {
            var scope = new MemberScope();
            foreach (var block in blocks)
            {
                if (block.WrapperClass is not { } wrapper)
                    continue;

                foreach (var member in wrapper.Members)
                {
                    switch (member)
                    {
                        case FieldDeclarationSyntax field:
                        {
                            var isConst = field.Modifiers.Any(SyntaxKind.ConstKeyword);
                            var annotated = HasKhamsinClassesAttribute(field.AttributeLists);
                            foreach (var variable in field.Declaration.Variables)
                            {
                                if (variable.Initializer?.Value is { } expression)
                                    scope.Add(variable.Identifier.ValueText, new Member(expression, isConst, annotated));
                            }

                            break;
                        }

                        case PropertyDeclarationSyntax property when TryGetPropertyExpression(property, out var expression):
                            scope.Add(
                                property.Identifier.ValueText,
                                new Member(expression, false, HasKhamsinClassesAttribute(property.AttributeLists)));
                            break;
                    }
                }
            }

            return scope;
        }

        internal bool TryGet(string name, out Member member) => _members.TryGetValue(name, out member!);

        internal bool TryGetConst(string name, out Member member)
            => _members.TryGetValue(name, out member!) && member.IsConst;

        private void Add(string name, Member member)
        {
            if (!_members.ContainsKey(name))
                _members.Add(name, member);
        }
    }

    /// <summary>
    /// Syntax-only version of <c>KhamsinClassesSyntax</c>: literals, concatenation, ternaries,
    /// coalescing, constant interpolation and references to const or annotated members.
    /// </summary>
    private sealed class Evaluator(MemberScope scope)
    {
        private readonly HashSet<string> _visiting = new(StringComparer.Ordinal);

        internal bool TryEvaluateMember(string name, Member member, List<string> values)
        {
            if (!_visiting.Add(name))
                return false;

            try
            {
                return TryEvaluate(member.Expression, values);
            }
            finally
            {
                _visiting.Remove(name);
            }
        }

        internal bool TryEvaluate(ExpressionSyntax expression, List<string> values)
        {
            switch (expression)
            {
                case LiteralExpressionSyntax literal:
                    if (literal.IsKind(SyntaxKind.NullLiteralExpression))
                    {
                        values.Add(string.Empty);
                        return true;
                    }

                    if (literal.IsKind(SyntaxKind.StringLiteralExpression))
                    {
                        values.Add(literal.Token.ValueText);
                        return true;
                    }

                    return false;

                case ParenthesizedExpressionSyntax parenthesized:
                    return TryEvaluate(parenthesized.Expression, values);

                case CastExpressionSyntax cast:
                    return TryEvaluate(cast.Expression, values);

                case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.AddExpression):
                    return TryEvaluateConcatenation(binary.Left, binary.Right, values);

                case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.CoalesceExpression):
                    return TryEvaluateBoth(binary.Left, binary.Right, values);

                case ConditionalExpressionSyntax conditional:
                    return TryEvaluateBoth(conditional.WhenTrue, conditional.WhenFalse, values);

                case InterpolatedStringExpressionSyntax interpolated:
                    return TryEvaluateInterpolated(interpolated, values);

                case DefaultExpressionSyntax:
                    values.Add(string.Empty);
                    return true;

                case IdentifierNameSyntax:
                case MemberAccessExpressionSyntax:
                {
                    var name = ReferencedName(expression);
                    if (name is null || !scope.TryGet(name, out var member) || member is { IsConst: false, Annotated: false })
                        return false;

                    return TryEvaluateMember(name, member, values);
                }

                default:
                    return false;
            }
        }

        private bool TryEvaluateConcatenation(ExpressionSyntax left, ExpressionSyntax right, List<string> values)
        {
            var leftValues = new List<string>();
            var rightValues = new List<string>();
            if (!TryEvaluate(left, leftValues) || !TryEvaluate(right, rightValues))
                return false;

            foreach (var leftValue in leftValues)
            foreach (var rightValue in rightValues)
                values.Add(leftValue + rightValue);

            return true;
        }

        private bool TryEvaluateBoth(ExpressionSyntax left, ExpressionSyntax right, List<string> values)
        {
            var leftValues = new List<string>();
            var rightValues = new List<string>();
            if (!TryEvaluate(left, leftValues) || !TryEvaluate(right, rightValues))
                return false;

            values.AddRange(leftValues);
            values.AddRange(rightValues);
            return true;
        }

        private bool TryEvaluateInterpolated(InterpolatedStringExpressionSyntax interpolated, List<string> values)
        {
            var results = new List<string> { string.Empty };
            foreach (var content in interpolated.Contents)
            {
                switch (content)
                {
                    case InterpolatedStringTextSyntax text:
                    {
                        var fragment = text.TextToken.ValueText;
                        for (var i = 0; i < results.Count; i++)
                            results[i] += fragment;

                        break;
                    }

                    case InterpolationSyntax interpolation:
                    {
                        if (interpolation.AlignmentClause is not null || interpolation.FormatClause is not null)
                            return false;

                        var holes = new List<string>();
                        if (!TryEvaluate(interpolation.Expression, holes))
                            return false;

                        var combined = new List<string>(results.Count * holes.Count);
                        foreach (var result in results)
                        foreach (var hole in holes)
                            combined.Add(result + hole);

                        results = combined;
                        break;
                    }

                    default:
                        return false;
                }
            }

            values.AddRange(results);
            return true;
        }
    }
}
