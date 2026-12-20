using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Khamsin;

public static class UtilitySheet
{
    /// <summary>Parses a utility sheet. Returns false and fills <paramref name="errors"/> when any entry is invalid.</summary>
    public static bool TryParse(string? text, out IReadOnlyList<UtilityDefinition> definitions, out IReadOnlyList<string> errors)
    {
        definitions = Array.Empty<UtilityDefinition>();
        var collected = new List<string>();
        var sheet = new Parser(text, collected);
        sheet.Parse();

        errors = collected;
        if (collected.Count > 0)
            return false;

        definitions = sheet.Definitions;
        return true;
    }

    /// <summary>
    /// The consumed annotations. They are exact names, not a prefix: the engine itself emits
    /// <c>--khamsin-*</c> CSS variables (ring, shadow, translate, mask), and those declarations
    /// must keep flowing into the utility's CSS.
    /// </summary>
    private static readonly HashSet<string> MetadataProperties = new(StringComparer.Ordinal)
    {
        "--khamsin-path",
        "--khamsin-composes",
        "--khamsin-flags",
        "--khamsin-order",
        "--khamsin-infer",
        "--khamsin-template",
        "--khamsin-arbitrary",
        "--khamsin-token",
        "--khamsin-token-index",
        "--khamsin-token-template",
        "--khamsin-child",
        "--khamsin-fraction",
    };

    private sealed class Parser
    {
        private sealed class ValueSet
        {
            internal readonly List<KeyValuePair<string, string>> Rows = [];
        }

        private sealed class UtilityBlock
        {
            internal string Name = string.Empty;
            internal int Line;
            internal readonly List<KeyValuePair<string, string>> Declarations = [];
            internal readonly List<KeyValuePair<string, string>> ValuesRows = [];
            internal readonly List<string> Composes = [];
            internal readonly List<string> Flags = [];
            internal readonly List<string> Sources = [];
            internal string? Path;
            internal string? Order;
            internal string? Infer;
            internal string? ChildSelector;
            internal string? ChildDeclarations;
            internal string? Template;
            internal string? ArbitraryTemplate;
            internal string? Token;
            internal string? TokenIndex;
            internal string? TokenTemplate;
            internal string? Child;
            internal string? FractionTemplate;
        }

        private readonly List<string> errors;
        private readonly List<UtilityDefinition> definitions = [];
        private readonly Dictionary<string, ValueSet> sets = new(StringComparer.Ordinal);
        private string text;
        private int position;
        private int lineBase = 1;

        internal Parser(string? text, List<string> errors)
        {
            this.errors = errors;
            var source = text ?? string.Empty;
            this.text = CssSyntax.StripComments(source, out var unterminatedAt);
            if (unterminatedAt < 0)
                return;

            // A sheet that ends inside a comment or a string cannot be scanned reliably: report the
            // opener and stop instead of parsing a truncated tail.
            var kind = unterminatedAt < source.Length && source[unterminatedAt] == '/' ? "comment" : "string literal";
            errors.Add($"Line {CssSyntax.LineAt(source, unterminatedAt)}: the {kind} is never closed.");
            this.text = string.Empty;
        }

        internal IReadOnlyList<UtilityDefinition> Definitions => definitions;

        internal void Parse()
        {
            ParseContents([], string.Empty);
        }

        private void ParseContents(List<string> familyPath, string familyGroup)
        {
            while (true)
            {
                SkipWhitespace();
                if (position >= text.Length)
                    return;

                var atStart = position;
                var line = LineOf(atStart);
                if (text[position] != '@')
                {
                    var word = ReadWord();
                    errors.Add($"Line {line}: expected an at-rule (@utility, @khamsin-set, @khamsin-family), found '{word}'.");
                    return;
                }

                var at = ReadWord()!;
                switch (at)
                {
                    case "@khamsin-set":
                        ParseSet(line);
                        continue;

                    case "@utility":
                    {
                        var name = ReadWord();
                        if (name is null || name.Length == 0)
                        {
                            errors.Add($"Line {line}: @utility needs a name before its '{{' body.");
                            return;
                        }

                        var body = ReadBlock(out var unclosed);
                        if (body is null)
                        {
                            errors.Add(unclosed
                                ? $"Line {line}: the @utility block is never closed."
                                : $"Line {line}: the @utility block needs a '{{' body.");
                            return;
                        }

                        CompileUtility(name, familyPath, familyGroup, body, line);
                        continue;
                    }

                    case "@khamsin-family":
                    {
                        var segment = ReadWord();
                        if (segment is null || segment.Length == 0)
                        {
                            errors.Add($"Line {line}: @khamsin-family needs a name before its '{{' body.");
                            return;
                        }

                        var body = ReadBlock(out var unclosed);
                        if (body is null)
                        {
                            errors.Add(unclosed
                                ? $"Line {line}: the @khamsin-family block is never closed."
                                : $"Line {line}: the @khamsin-family block needs a '{{' body.");
                            return;
                        }

                        // The body is its own parse scope: swap the scan text and keep error lines
                        // anchored to the family header's position in the sheet.
                        var outerText = text;
                        var outerPosition = position;
                        var outerLineBase = lineBase;
                        text = body;
                        position = 0;
                        lineBase = line;
                        ParseContents([.. familyPath, segment], familyPath.Count == 0 ? segment : familyGroup + "/" + segment);
                        text = outerText;
                        position = outerPosition;
                        lineBase = outerLineBase;
                        continue;
                    }

                    default:
                        errors.Add($"Line {line}: unknown at-rule '{at}'.");
                        return;
                }
            }
        }

        private void ParseSet(int line)
        {
            var name = ReadWord();
            var body = ReadBlock(out var unclosed);
            if (name is null || name.Length == 0)
            {
                errors.Add($"Line {line}: @khamsin-set needs a name before its '{{' body.");
                return;
            }

            if (body is null)
            {
                errors.Add(unclosed
                    ? $"Line {line}: the @khamsin-set block is never closed."
                    : $"Line {line}: the @khamsin-set block needs a '{{' body.");
                return;
            }

            if (!name.StartsWith("--", StringComparison.Ordinal))
            {
                errors.Add($"Line {line}: set names start with '--'.");
                return;
            }

            if (sets.ContainsKey(name))
            {
                errors.Add($"Line {line}: the set '{name}' is already declared.");
                return;
            }

            var set = new ValueSet();
            var keys = new HashSet<string>(StringComparer.Ordinal);
            var rows = body.Split('\n');
            for (var i = 0; i < rows.Length; i++)
            {
                var rowLine = line + i;
                var row = rows[i].Trim().TrimEnd(';').Trim();
                if (row.Length == 0 || row.StartsWith("//", StringComparison.Ordinal))
                    continue;

                var colon = row.IndexOf(':');
                if (colon <= 0)
                {
                    errors.Add($"Line {rowLine}: a set row must be written as --key: value.");
                    continue;
                }

                var key = row.Substring(0, colon).Trim();
                var value = row.Substring(colon + 1).Trim();
                if (key.Length <= 2 || !key.StartsWith("--", StringComparison.Ordinal))
                {
                    errors.Add($"Line {rowLine}: set keys start with '--' and name a suffix.");
                    continue;
                }

                if (value.Length == 0)
                {
                    errors.Add($"Line {rowLine}: the set row '{key}' needs a value.");
                    continue;
                }

                var suffix = key.Substring(2);
                if (suffix == "_")
                    suffix = string.Empty;

                if (!keys.Add(suffix))
                {
                    errors.Add($"Line {rowLine}: the set row '{key}' is declared twice.");
                    continue;
                }

                set.Rows.Add(new(suffix, value));
            }

            sets[name] = set;
        }

        private void CompileUtility(string name, List<string> familyPath, string familyGroup, string body, int line)
        {
            var block = ParseBody(name, body, line);
            if (block is null)
                return;

            var definition = Compile(block, familyPath, familyGroup, line);
            if (definition is not null)
                definitions.Add(definition);
        }

        private UtilityBlock? ParseBody(string name, string body, int line)
        {
            var block = new UtilityBlock { Name = name, Line = line };
            var position = 0;

            int BodyLine(int index) => CssSyntax.LineAt(body, index, line);

            while (position < body.Length)
            {
                while (position < body.Length && (char.IsWhiteSpace(body[position]) || body[position] == ';'))
                    position++;

                if (position >= body.Length)
                    break;

                var itemLine = BodyLine(position);
                if (body[position] == '@')
                {
                    var brace = CssSyntax.FindTopLevelOpener(body, position);
                    if (brace < 0)
                    {
                        errors.Add($"Line {itemLine}: a nested at-rule needs a '{{' body.");
                        return null;
                    }

                    var at = body.Substring(position, brace - position).Trim();
                    if (!CssSyntax.TryReadBraces(body, brace, out var inner, out var end))
                    {
                        errors.Add($"Line {itemLine}: the nested at-rule '{at}' is never closed.");
                        return null;
                    }

                    position = end;
                    if (at == "@khamsin-values")
                    {
                        ParseValuesMap(block, inner, itemLine);
                        continue;
                    }

                    errors.Add($"Line {itemLine}: unknown nested at-rule '{at}'.");
                    return null;
                }

                if (body[position] == '&')
                {
                    var brace = CssSyntax.FindTopLevelOpener(body, position);
                    if (brace < 0)
                    {
                        errors.Add($"Line {itemLine}: a child block needs a '{{' body.");
                        return null;
                    }

                    var selector = body.Substring(position + 1, brace - (position + 1)).Replace(" ", string.Empty).TrimStart('&');
                    if (!CssSyntax.TryReadBraces(body, brace, out var inner, out var end))
                    {
                        errors.Add($"Line {itemLine}: the child block is never closed.");
                        return null;
                    }

                    position = end;
                    if (selector.Length == 0)
                    {
                        errors.Add($"Line {itemLine}: the child block needs a selector.");
                        return null;
                    }

                    if (block.ChildSelector is not null)
                    {
                        errors.Add($"Line {itemLine}: the entry already declares a child block.");
                        return null;
                    }

                    block.ChildSelector = selector;
                    block.ChildDeclarations = inner;
                    continue;
                }

                var terminator = CssSyntax.IndexOfTopLevel(body, ';', position);
                if (terminator < 0)
                    terminator = body.Length;

                var item = body.Substring(position, terminator - position).Trim();
                position = terminator < body.Length ? terminator + 1 : terminator;
                if (item.Length == 0)
                    continue;

                if (item.StartsWith("--value(", StringComparison.Ordinal))
                {
                    // A standalone binding source: declares where values come from.
                    block.Sources.Add(item);
                    continue;
                }

                if (!CssSyntax.IsBalanced(item))
                {
                    errors.Add($"Line {itemLine}: the declaration is not balanced.");
                    return null;
                }

                var colon = CssSyntax.IndexOfTopLevel(item, ':');
                if (colon <= 0)
                {
                    errors.Add($"Line {itemLine}: expected 'property: value', a --value source, or a nested block inside @utility.");
                    return null;
                }

                var property = item.Substring(0, colon).Trim();
                var value = item.Substring(colon + 1).Trim();
                if (MetadataProperties.Contains(property))
                {
                    if (!TryApplyMetadata(block, property, value))
                    {
                        errors.Add($"Line {itemLine}: unknown metadata '{property}'.");
                        return null;
                    }

                    continue;
                }

                block.Declarations.Add(new(property, value));
            }

            return block;
        }

        private void ParseValuesMap(UtilityBlock block, string inner, int line)
        {
            var rows = inner.Split('\n');
            for (var i = 0; i < rows.Length; i++)
            {
                var row = rows[i].Trim();
                if (row.Length == 0 || row.StartsWith("//", StringComparison.Ordinal))
                    continue;

                var space = row.IndexOf(' ');
                var key = space < 0 ? row : row.Substring(0, space);
                var value = space < 0 ? string.Empty : row.Substring(space + 1).Trim();
                if (key == "_")
                    key = string.Empty;

                if (value.Length == 0)
                {
                    errors.Add($"Line {line + i}: a values row must be written as <key> <declaration>.");
                    continue;
                }

                block.ValuesRows.Add(new(key, value));
            }
        }

        private static bool TryApplyMetadata(UtilityBlock block, string property, string value)
        {
            switch (property)
            {
                case "--khamsin-path":
                    block.Path = value;
                    return true;
                case "--khamsin-composes":
                    AddNames(block.Composes, value);
                    return true;
                case "--khamsin-flags":
                    AddNames(block.Flags, value);
                    return true;
                case "--khamsin-order":
                    block.Order = value;
                    return true;
                case "--khamsin-infer":
                    block.Infer = value;
                    return true;
                case "--khamsin-template":
                    block.Template = Semicolons(value);
                    return true;
                case "--khamsin-arbitrary":
                    block.ArbitraryTemplate = Semicolons(value);
                    return true;
                case "--khamsin-token":
                    block.Token = value;
                    return true;
                case "--khamsin-token-index":
                    block.TokenIndex = value;
                    return true;
                case "--khamsin-token-template":
                    block.TokenTemplate = Semicolons(value);
                    return true;
                case "--khamsin-child":
                    block.Child = value;
                    return true;
                case "--khamsin-fraction":
                    block.FractionTemplate = Semicolons(value);
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>The pipe is the annotation spelling of a declaration separator.</summary>
        private static string Semicolons(string value) => value.Replace('|', ';');

        /// <summary>Splits a comma-separated annotation list, ignoring the empty slots a doubled or
        /// trailing comma would add.</summary>
        private static void AddNames(List<string> names, string value)
        {
            foreach (var name in value.Split(','))
            {
                var trimmed = name.Trim();
                if (trimmed.Length > 0)
                    names.Add(trimmed);
            }
        }

        private UtilityDefinition? Compile(UtilityBlock block, List<string> familyPath, string familyGroup, int line)
        {
            var name = block.Name;
            var negative = name.StartsWith("-", StringComparison.Ordinal);
            if (negative)
                name = name.Substring(1);

            var functional = name.EndsWith("-*", StringComparison.Ordinal);
            var prefix = functional ? name.Substring(0, name.Length - 2) : name;
            if (!IsValidPrefix(prefix))
            {
                errors.Add($"Line {line}: prefix '{prefix}' is not a valid utility prefix.");
                return null;
            }

            UtilityDefinition definition;
            if (functional)
            {
                var compiled = CompileFunctional(block, prefix, negative, line);
                if (compiled is null)
                    return null;

                definition = compiled;
            }
            else
            {
                if (negative)
                {
                    errors.Add($"Line {line}: static utilities cannot be negative.");
                    return null;
                }

                if (block.Declarations.Count == 0 && block.ChildDeclarations is null &&
                    block.Template is null && !block.Flags.Contains("label"))
                {
                    errors.Add($"Line {line}: the static utility needs at least one declaration.");
                    return null;
                }

                definition = new UtilityDefinition(UtilityKind.Static, prefix, null, block.Template, line)
                {
                    Declarations = JoinDeclarations(block.Declarations),
                    ChildDeclarations = block.ChildDeclarations,
                };
            }

            ApplyMetadataToDefinition(definition, block, familyPath, familyGroup, line, negative);
            return definition;
        }

        private UtilityDefinition? CompileFunctional(UtilityBlock block, string prefix, bool negative, int line)
        {
            var literals = new List<string>();
            var references = new List<string>();
            var types = new List<string>();
            var hasFallback = false;
            var hasNumber = false;
            var hasRatio = false;
            var hasColor = false;
            var isSpacing = block.Flags.Contains("spacing");
            string? numberScale = null;

            var templateParts = new List<string>();
            var tokenPatternParts = new List<string>();
            var sources = new List<string>(block.Sources);

            foreach (var pair in block.Declarations)
            {
                var property = pair.Key;
                var value = pair.Value;
                if (HasTokenPlaceholder(value))
                {
                    // A raw token pattern: the token reference supplies the values. It stays in the
                    // template too, so sibling plain declarations keep their order and shape.
                    tokenPatternParts.Add(property + ":" + value);
                    templateParts.Add(property + ":" + value);
                    continue;
                }

                if (value.StartsWith("--spacing(", StringComparison.Ordinal))
                {
                    isSpacing = true;
                    if (!CssSyntax.TryReadParenthesized(value, 9, out var inner))
                    {
                        errors.Add($"Line {line}: the --spacing wrapper is never closed.");
                        return null;
                    }

                    value = inner;
                    if (value.StartsWith("calc(", StringComparison.Ordinal) && value.EndsWith(")", StringComparison.Ordinal))
                    {
                        value = value.Substring(5, value.Length - 6).Trim();
                        // `calc(--value(integer) * -1)` is the negative marker: the engine negates by
                        // kind, so the factor must not leak into the template.
                        var star = value.LastIndexOf('*');
                        if (star > 0 && value.Substring(0, star).TrimEnd().EndsWith(")", StringComparison.Ordinal))
                            value = value.Substring(0, star).TrimEnd();
                    }
                }
                else if (value.StartsWith("calc(", StringComparison.Ordinal))
                {
                    if (CssSyntax.TryReadParenthesized(value, 4, out var inner) &&
                        inner.StartsWith("--value(", StringComparison.Ordinal))
                    {
                        var multiply = inner.LastIndexOf('*');
                        if (multiply > 0)
                        {
                            numberScale = inner.Substring(multiply + 1).Trim();
                            hasNumber = true;
                            value = inner.Substring(0, multiply).TrimEnd(); // The factor rides on NumberScale.
                        }
                    }
                }

                if (value.StartsWith("--value(", StringComparison.Ordinal))
                {
                    var argsEnd = CssSyntax.MatchingDelimiter(value, 7);
                    if (argsEnd < 0)
                    {
                        errors.Add($"Line {line}: the --value function is never closed.");
                        return null;
                    }

                    sources.Add(value.Substring(0, argsEnd + 1));
                    var suffix = value.Substring(argsEnd + 1).Trim();
                    templateParts.Add(property + ":{v}" + suffix);
                    continue;
                }

                templateParts.Add(property + ":" + value);
            }

            foreach (var source in sources)
            {
                var argsEnd = CssSyntax.MatchingDelimiter(source, 7);
                if (argsEnd < 0)
                {
                    errors.Add($"Line {line}: the --value function is never closed.");
                    return null;
                }

                var arguments = CssSyntax.SplitTopLevel(source.Substring(8, argsEnd - 8), ',');
                if (arguments is null)
                {
                    errors.Add($"Line {line}: the --value arguments are not balanced.");
                    return null;
                }

                foreach (var argument in arguments)
                {
                    var arg = argument.Trim();
                    if (arg.Length == 0)
                        continue;

                    if (IsQuotedLiteral(arg))
                        literals.Add(arg.Substring(1, arg.Length - 2));
                    else if (arg.StartsWith("[", StringComparison.Ordinal) && arg.EndsWith("]", StringComparison.Ordinal) && arg.Length >= 2)
                    {
                        var type = arg.Substring(1, arg.Length - 2);
                        if (type.Length == 0)
                        {
                            errors.Add($"Line {line}: the arbitrary type '[]' needs a type name or '*'.");
                            return null;
                        }

                        if (type == "*")
                            hasFallback = true;
                        else
                            types.Add(type);
                    }
                    else if (arg is "integer" or "number")
                        hasNumber = true;
                    else if (arg == "ratio")
                        hasRatio = true;
                    else if (arg == "color")
                        hasColor = true;
                    else if (arg.StartsWith("--", StringComparison.Ordinal))
                        references.Add(arg);
                    else
                        literals.Add(arg);
                }
            }

            var kind = isSpacing ? UtilityKind.Spacing : hasColor ? UtilityKind.Color : UtilityKind.Enum;
            var tokenPattern = string.Join(";", tokenPatternParts);
            var template = block.Template ?? string.Join(";", templateParts);
            if (template.Length == 0 && tokenPattern.Length == 0 && block.ArbitraryTemplate is null && block.ValuesRows.Count == 0)
            {
                errors.Add($"Line {line}: the functional utility needs a declaration with --value, a token pattern or --khamsin-arbitrary.");
                return null;
            }

            var definition = new UtilityDefinition(kind, prefix, null, template.Length > 0 ? template : null, line)
            {
                AllowNegative = negative,
                AcceptsNumber = hasNumber,
                AcceptsFraction = hasRatio,
                AcceptsArbitrary = !block.Flags.Contains("no-arbitrary"),
                ArbitraryFallback = hasFallback,
                ArbitraryNumberToLength = block.Flags.Contains("number-to-length"),
                ArbitraryTemplate = block.ArbitraryTemplate,
                NumberScale = numberScale,
            };

            if (tokenPattern.Length > 0)
                definition.TokenTemplate = tokenPattern;

            if (types.Count > 0)
            {
                definition.ArbitraryTypes = types.ToArray();
                definition.ArbitraryInferenceTypes = block.Infer is not null
                    ? block.Infer.Split(',').Select(t => t.Trim()).ToArray()
                    : types.ToArray();
            }

            if (hasColor)
                definition.Kind = UtilityKind.Color;

            // Value sources, in encounter order: set/theme references, then literals, then maps.
            foreach (var reference in references)
                ExpandReference(definition, reference, line, isSpacing);

            if (literals.Count > 0)
            {
                var values = EnsureValues(definition, isSpacing);
                foreach (var literal in literals)
                    values.Add(new(literal, (definition.Template ?? string.Empty).Replace("{v}", literal)));
            }

            if (block.ValuesRows.Count > 0)
            {
                var values = EnsureValues(definition, isSpacing);
                foreach (var row in block.ValuesRows)
                    values.Add(new(row.Key, row.Value));
            }

            return definition;
        }

        private static bool HasTokenPlaceholder(string value) =>
            value.IndexOf("{v}", StringComparison.Ordinal) >= 0 ||
            value.IndexOf("{tv}", StringComparison.Ordinal) >= 0 ||
            value.IndexOf("{colored}", StringComparison.Ordinal) >= 0;

        private static bool IsQuotedLiteral(string value) =>
            value.Length >= 2 && value[0] is '"' or '\'' && value[value.Length - 1] == value[0];

        /// <summary>Returns the mutable value list of a definition, keeping whatever another source
        /// already stored instead of assuming a concrete list type.</summary>
        private static List<KeyValuePair<string, string>> EnsureValues(UtilityDefinition definition, bool isSpacing)
        {
            var existing = isSpacing ? definition.Keywords : definition.Values;
            if (existing is List<KeyValuePair<string, string>> list)
                return list;

            list = existing is null ? [] : [.. existing];
            if (isSpacing)
                definition.Keywords = list;
            else
                definition.Values = list;

            return list;
        }

        private void ExpandReference(UtilityDefinition definition, string reference, int line, bool isSpacing)
        {
            var isTheme = reference.EndsWith("*", StringComparison.Ordinal);
            var name = isTheme ? reference.Substring(0, reference.Length - 2) : reference.Substring(2);
            if (!isTheme)
            {
                if (!sets.TryGetValue(reference, out var set))
                {
                    errors.Add($"Line {line}: unknown set '{reference}'.");
                    return;
                }

                var values = EnsureValues(definition, isSpacing);
                foreach (var row in set.Rows)
                    values.Add(new(row.Key, (definition.Template ?? string.Empty).Replace("{v}", row.Value)));

                return;
            }

            definition.TokenFamily = ParseToken(name);
            if (definition.TokenFamily == UtilityTokenFamily.None)
            {
                errors.Add($"Line {line}: unknown theme namespace '{reference}'.");
                return;
            }

            definition.TokenTemplate = definition.Template;
            definition.TokenIndex = definition.Kind == UtilityKind.Spacing
                ? definition.Keywords?.Count ?? 0
                : definition.Values?.Count ?? 0;
        }

        private void ApplyMetadataToDefinition(UtilityDefinition definition, UtilityBlock block, List<string> familyPath, string familyGroup, int line, bool negative)
        {
            definition.AllowNegative |= negative;
            if (block.ChildDeclarations is not null)
                definition.ChildDeclarations = block.ChildDeclarations;
            if (block.Child is not null)
                definition.ChildSelector = block.Child;
            if (block.Template is not null)
                definition.Template = block.Template;
            if (block.ArbitraryTemplate is not null)
                definition.ArbitraryTemplate = block.ArbitraryTemplate;
            if (block.FractionTemplate is not null)
            {
                definition.FractionTemplate = block.FractionTemplate;
                definition.AcceptsFraction = true;
            }

            if (block.Token is not null)
            {
                definition.TokenFamily = ParseToken(block.Token);
                if (definition.TokenFamily == UtilityTokenFamily.None)
                {
                    errors.Add($"Line {line}: unknown token family '{block.Token}'.");
                    return;
                }
            }

            if (block.TokenTemplate is not null)
                definition.TokenTemplate = block.TokenTemplate;

            if (block.TokenIndex is not null)
            {
                if (!int.TryParse(block.TokenIndex, NumberStyles.Integer, CultureInfo.InvariantCulture, out var tokenIndex))
                {
                    errors.Add($"Line {line}: the token index '{block.TokenIndex}' is not a number.");
                    return;
                }

                definition.TokenIndex = tokenIndex;
            }

            definition.Composes = block.Composes.Count > 0 ? block.Composes : null;

            if (block.Order is not null)
            {
                if (!int.TryParse(block.Order, NumberStyles.Integer, CultureInfo.InvariantCulture, out var order))
                {
                    errors.Add($"Line {line}: the order '{block.Order}' is not a number.");
                    return;
                }

                definition.Order = order;
            }

            foreach (var flag in block.Flags)
            {
                switch (flag)
                {
                    case "no-arbitrary":
                        definition.AcceptsArbitrary = false;
                        break;
                    case "colored-shadow":
                        definition.TokenColored = true;
                        break;
                    case "number-to-length":
                        definition.ArbitraryNumberToLength = true;
                        break;
                    case "negative":
                        definition.AllowNegative = true;
                        break;
                    case "number":
                        definition.AcceptsNumber = true;
                        break;
                    case "fraction":
                        definition.AcceptsFraction = true;
                        break;
                    case "percentage":
                        definition.AcceptsPercentage = true;
                        break;
                    case "spacing-number":
                        // mask-t-from-4: a bare number is a multiple of the spacing unit.
                        definition.AcceptsNumber = true;
                        definition.NumberScale = "var(--spacing)";
                        break;
                    case "label":
                        definition.AcceptsLabel = true;
                        break;
                    case "line-height-modifier":
                        definition.Modifier = UtilityModifier.LineHeight;
                        break;
                    case "alpha-modifier":
                        definition.Modifier = UtilityModifier.Alpha;
                        break;
                    case "interpolation-modifier":
                        definition.Modifier = UtilityModifier.Interpolation;
                        break;
                    case "negate-values":
                        definition.NegatesValues = true;
                        definition.AllowNegative = true;
                        break;
                    case "breakpoint-container":
                        definition.BreakpointContainer = true;
                        break;
                    case "spacing":
                        definition.Kind = UtilityKind.Spacing;
                        break;
                    case "color":
                        definition.Kind = UtilityKind.Color;
                        break;
                    default:
                        errors.Add($"Line {line}: unknown flag '{flag}'.");
                        return;
                }
            }

            if (block.ChildSelector is not null)
                definition.ChildSelector = block.ChildSelector;

            if (block.Path is not null)
            {
                definition.Group = block.Path;
                return;
            }

            if (familyPath.Count > 0)
            {
                definition.Group = familyGroup;
                return;
            }

            var source = definition.Template ?? definition.Declarations;
            if (source is null)
            {
                errors.Add($"Line {line}: the conflict group cannot be derived from a value-less entry; add --khamsin-path.");
                return;
            }

            var colon = source.IndexOf(':');
            var candidate = colon > 0 ? source.Substring(0, colon) : string.Empty;
            if (candidate.Length == 0 || !IsValidGroup(candidate))
            {
                errors.Add($"Line {line}: the conflict group cannot be derived from '{source}'; add --khamsin-path.");
                return;
            }

            definition.Group = candidate;
        }

        private static string JoinDeclarations(List<KeyValuePair<string, string>> declarations)
        {
            var builder = new StringBuilder();
            foreach (var declaration in declarations)
            {
                if (builder.Length > 0)
                    builder.Append(';');

                builder.Append(declaration.Key).Append(':').Append(declaration.Value);
            }

            return builder.ToString();
        }

        private void SkipWhitespace()
        {
            while (position < text.Length && char.IsWhiteSpace(text[position]))
                position++;
        }

        private string? ReadWord()
        {
            SkipWhitespace();
            var start = position;
            while (position < text.Length && !char.IsWhiteSpace(text[position]) && text[position] != '{' && text[position] != '}')
                position++;

            return position > start ? text.Substring(start, position - start) : null;
        }

        private string? ReadBlock(out bool unclosed)
        {
            unclosed = false;
            SkipWhitespace();
            if (position >= text.Length || text[position] != '{')
                return null;

            if (!CssSyntax.TryReadBraces(text, position, out var body, out var end))
            {
                unclosed = true;
                return null;
            }

            position = end;
            return body;
        }

        private int LineOf(int position) => CssSyntax.LineAt(text, position, lineBase);

        private static UtilityTokenFamily ParseToken(string value) => value.Trim().TrimStart('-').ToLowerInvariant() switch
        {
            "radius" => UtilityTokenFamily.Radius,
            "shadow" => UtilityTokenFamily.Shadow,
            "text" => UtilityTokenFamily.Text,
            "ease" => UtilityTokenFamily.Ease,
            "font" => UtilityTokenFamily.Font,
            "container" => UtilityTokenFamily.Container,
            "animation" => UtilityTokenFamily.Animation,
            _ => UtilityTokenFamily.None,
        };

        private static bool IsValidPrefix(string prefix)
        {
            if (prefix.Length == 0 || prefix.Contains('{') || prefix.Contains('}') || prefix.Contains(';'))
                return false;

            foreach (var c in prefix)
                if (c is not (>= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '-' or '_' or '/' or '@' or '.' or '%' or ':' or '!'))
                    return false;

            return true;
        }

        private static bool IsValidGroup(string group)
        {
            if (group.Length == 0)
                return false;

            foreach (var c in group)
                if (c is not (>= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '-' or '_' or '/'))
                    return false;

            return true;
        }
    }
}
