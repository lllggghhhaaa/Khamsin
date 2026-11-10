using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Khamsin.Generators;

/// <summary>
/// Evaluates <c>[KhamsinClasses]</c> members. The value must be a closed compile-time set: string
/// literals (regular, verbatim, raw), constant interpolation, concatenation, both ternary branches,
/// both null-coalescing branches, constants, and references to other annotated members. Anything
/// else is reported as KHM008 and contributes no classes.
/// </summary>
internal static class KhamsinClassesSyntax
{
    internal const string AttributeName = "Khamsin.KhamsinClassesAttribute";

    /// <summary>
    /// Matches field declarations once. Multiple variables share the declaration attribute, so the
    /// transform evaluates every declarator; duplicates are merged by the manifest pipeline.
    /// </summary>
    internal static bool IsCandidate(SyntaxNode node)
        => node is FieldDeclarationSyntax or VariableDeclaratorSyntax or PropertyDeclarationSyntax;

    internal static KhamsinClassesResult Extract(GeneratorAttributeSyntaxContext context, CancellationToken cancellationToken)
    {
        var manifests = ImmutableArray.CreateBuilder<KxManifest>();
        var diagnostics = ImmutableArray.CreateBuilder<KhamsinClassesDiagnostic>();
        var model = context.SemanticModel;

        var symbols = new List<ISymbol>();
        if (context.TargetSymbol is IFieldSymbol or IPropertySymbol)
        {
            // Attribute targets are reported per declarator for fields and per declaration for
            // properties, so the symbol is the authoritative member.
            symbols.Add(context.TargetSymbol);
        }
        else
        {
            switch (context.TargetNode)
            {
                case VariableDeclaratorSyntax variable:
                    if (model.GetDeclaredSymbol(variable, cancellationToken) is IFieldSymbol fieldSymbol)
                        symbols.Add(fieldSymbol);

                    break;

                case FieldDeclarationSyntax field:
                    foreach (var declared in field.Declaration.Variables)
                        if (model.GetDeclaredSymbol(declared, cancellationToken) is IFieldSymbol declaredSymbol)
                            symbols.Add(declaredSymbol);

                    break;

                case PropertyDeclarationSyntax property:
                    if (model.GetDeclaredSymbol(property, cancellationToken) is IPropertySymbol propertySymbol)
                        symbols.Add(propertySymbol);

                    break;
            }
        }

        if (symbols.Count == 0)
            return KhamsinClassesResult.Empty;

        foreach (var symbol in symbols)
        {
            var containing = symbol.ContainingType;
            if (containing is null)
                continue;

            var state = new EvalState(model, cancellationToken, diagnostics);
            var values = new List<string>();
            if (!TryEvaluateMember(symbol, state, values))
                continue;

            var classes = new List<string>();
            foreach (var value in values)
                foreach (var token in KhamsinEngine.Tokenize(value))
                    if (!classes.Contains(token))
                        classes.Add(token);

            if (classes.Count == 0)
                continue;

            manifests.Add(new KxManifest(
                KxSyntax.ToFullName(containing),
                KxSyntax.AccessibilityOf(containing),
                KxSyntax.IsComponent(containing),
                KxSyntax.CanBeExtended(containing),
                [.. classes]));
        }

        return new KhamsinClassesResult(manifests.ToImmutable(), diagnostics.ToImmutable());
    }

    private sealed class EvalState
    {
        internal EvalState(SemanticModel model, CancellationToken cancellationToken, ImmutableArray<KhamsinClassesDiagnostic>.Builder diagnostics)
        {
            Model = model;
            CancellationToken = cancellationToken;
            Diagnostics = diagnostics;
        }

        internal SemanticModel Model { get; }

        internal CancellationToken CancellationToken { get; }

        internal ImmutableArray<KhamsinClassesDiagnostic>.Builder Diagnostics { get; }

        internal HashSet<ISymbol> Visiting { get; } = new(SymbolEqualityComparer.Default);

        internal void Report(Location location, string text)
            => Diagnostics.Add(new KhamsinClassesDiagnostic(Trim(text), location));
    }

    private static bool TryEvaluateMember(ISymbol symbol, EvalState state, List<string> values)
    {
        if (!state.Visiting.Add(symbol))
        {
            state.Report(MemberLocation(symbol), symbol.Name);
            return false;
        }

        try
        {
            foreach (var reference in symbol.DeclaringSyntaxReferences)
            {
                var syntax = reference.GetSyntax(state.CancellationToken);
                switch (syntax)
                {
                    case VariableDeclaratorSyntax { Initializer.Value: { } initializer }:
                        return TryEvaluate(initializer, state, values);

                    case PropertyDeclarationSyntax property:
                        if (TryPropertyExpression(property, out var expression))
                            return TryEvaluate(expression, state, values);

                        break;
                }
            }

            state.Report(MemberLocation(symbol), symbol.Name);
            return false;
        }
        finally
        {
            state.Visiting.Remove(symbol);
        }
    }

    /// <summary>Reads a property initializer, expression body, or a getter with one return value.</summary>
    private static bool TryPropertyExpression(PropertyDeclarationSyntax property, out ExpressionSyntax expression)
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

    private static bool TryEvaluate(ExpressionSyntax expression, EvalState state, List<string> values)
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

                break;

            case ParenthesizedExpressionSyntax parenthesized:
                return TryEvaluate(parenthesized.Expression, state, values);

            case CastExpressionSyntax cast:
                return TryEvaluate(cast.Expression, state, values);

            case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.AddExpression):
                return TryEvaluateConcatenation(binary.Left, binary.Right, state, values);

            case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.CoalesceExpression):
                return TryEvaluateBoth(binary.Left, binary.Right, state, values);

            case ConditionalExpressionSyntax conditional:
                return TryEvaluateBoth(conditional.WhenTrue, conditional.WhenFalse, state, values);

            case InterpolatedStringExpressionSyntax interpolated:
                return TryEvaluateInterpolated(interpolated, state, values);

            case DefaultExpressionSyntax:
                values.Add(string.Empty);
                return true;
        }

        // Const fields, locals and folded constant expressions (including constant interpolated
        // strings) are already known to the compiler. A constant null contributes nothing.
        var constant = state.Model.GetConstantValue(expression, state.CancellationToken);
        if (constant is { HasValue: true })
        {
            if (constant.Value is string constantText)
            {
                values.Add(constantText);
                return true;
            }

            if (constant.Value is null)
            {
                values.Add(string.Empty);
                return true;
            }
        }

        var symbol = state.Model.GetSymbolInfo(expression, state.CancellationToken).Symbol;
        if (symbol is IFieldSymbol or IPropertySymbol && HasAttribute(symbol))
            return TryEvaluateMember(symbol, state, values);

        state.Report(expression.GetLocation(), expression.ToString());
        return false;
    }

    private static bool TryEvaluateConcatenation(
        ExpressionSyntax left,
        ExpressionSyntax right,
        EvalState state,
        List<string> values)
    {
        var leftValues = new List<string>();
        var rightValues = new List<string>();
        if (!TryEvaluate(left, state, leftValues) || !TryEvaluate(right, state, rightValues))
            return false;

        foreach (var leftValue in leftValues)
        foreach (var rightValue in rightValues) 
            values.Add(leftValue + rightValue);

        return true;
    }

    private static bool TryEvaluateBoth(ExpressionSyntax left, ExpressionSyntax right, EvalState state, List<string> values)
    {
        var leftValues = new List<string>();
        var rightValues = new List<string>();
        if (!TryEvaluate(left, state, leftValues) || !TryEvaluate(right, state, rightValues))
            return false;

        values.AddRange(leftValues);
        values.AddRange(rightValues);
        return true;
    }

    private static bool TryEvaluateInterpolated(
        InterpolatedStringExpressionSyntax interpolated,
        EvalState state,
        List<string> values)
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
                    {
                        state.Report(interpolation.GetLocation(), interpolation.ToString());
                        return false;
                    }

                    var holeValues = new List<string>();
                    if (!TryEvaluate(interpolation.Expression, state, holeValues))
                        return false;

                    var combined = new List<string>(results.Count * holeValues.Count);
                    foreach (var result in results)
                    foreach (var holeValue in holeValues) 
                        combined.Add(result + holeValue);

                    results = combined;
                    break;
                }
            }
        }

        values.AddRange(results);
        return true;
    }

    private static bool HasAttribute(ISymbol symbol) =>
        symbol.GetAttributes().Any(attribute =>
            string.Equals(attribute.AttributeClass?.ToDisplayString(), AttributeName, StringComparison.Ordinal));

    private static Location MemberLocation(ISymbol symbol) =>
        symbol.Locations.FirstOrDefault() ?? Location.None;

    private static string Trim(string text)
    {
        if (text.Length > 60)
            return $"{text.Substring(0, 60)}...";

        return text;
    }
}
