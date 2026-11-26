namespace Khamsin.Core.Tests;

/// <summary>Coverage for the `@utility` sheet grammar: sets, theme namespaces, spacing, negatives,
/// number scaling, composition tails, child blocks and family groups.</summary>
public class UtilitySheetTests
{
    private static (KhamsinEngine Engine, IReadOnlyList<UtilityDefinition> Definitions) Compile(string sheet)
    {
        Assert.True(KhamsinEngine.TryParseUtilities([sheet], out var definitions, out var errors), string.Join("; ", errors));
        return (new KhamsinEngine(new KhamsinConfig().ToTheme(), definitions), definitions);
    }

    private static string Emit(KhamsinEngine engine, params string[] classes)
    {
        var result = engine.Generate(classes);
        Assert.Empty(result.UnknownClasses);
        return result.Css;
    }

    [Fact]
    public void Sets_bind_their_row_suffixes_as_values()
    {
        var (engine, definitions) = Compile("""
            @khamsin-set --chip-scale {
                --sm: 4px;
                --lg: 12px;
            }
            @utility chip-* { padding: --value(--chip-scale); }
            """);

        var entry = Assert.Single(definitions, d => d.Prefix == "chip");
        Assert.Equal(["sm", "lg"], entry.Values!.Select(v => v.Key));
        Assert.Contains(".chip-sm{padding:4px}", Emit(engine, "chip-sm"));
    }

    [Fact]
    public void Theme_namespaces_bind_through_the_token_template()
    {
        var (engine, _) = Compile("""
            @utility glow-* { box-shadow: {tv}; --value(--shadow-*); }
            """);

        var css = Emit(engine, "glow-md");
        Assert.Contains(".glow-md{box-shadow:0 4px 8px -2px rgb(19 31 45 / 0.10)", css);
        Assert.Contains("--shadow-md", css);
    }

    [Fact]
    public void Composition_tails_append_to_custom_utilities()
    {
        var (engine, _) = Compile("""
            @utility glow-* { box-shadow: {tv}; --value(--shadow-*); --khamsin-composes: ring; }
            """);

        var css = Emit(engine, "glow-md");
        Assert.Contains("box-shadow:var(--khamsin-ring-inset,)", css);
    }

    [Fact]
    public void Negative_spacing_negates_by_kind()
    {
        var (engine, _) = Compile("""
            @utility -pull-* { margin-top: --spacing(--value(integer)); }
            """);

        var css = Emit(engine, "-pull-2");
        Assert.Contains(".-pull-2{margin-top:calc(var(--spacing) * -2)}", css);
    }

    [Fact]
    public void Calc_factors_ride_the_number_scale()
    {
        var (engine, definitions) = Compile("""
            @utility double-* { width: calc(--value(integer) * 4); }
            """);

        Assert.Equal("4", Assert.Single(definitions).NumberScale);
        Assert.Contains(".double-3{width:12}", Emit(engine, "double-3"));
    }

    [Fact]
    public void Spacing_calc_negative_marker_does_not_leak_into_the_template()
    {
        var (engine, definitions) = Compile("""
            @utility -pull-* { margin-top: --spacing(calc(--value(integer) * -1)); }
            """);

        Assert.Equal("margin-top:{v}", Assert.Single(definitions).Template);
        Assert.Contains(".-pull-2{margin-top:calc(var(--spacing) * -2)}", Emit(engine, "-pull-2"));
    }

    [Fact]
    public void Inline_value_sources_are_not_duplicated()
    {
        // The reference expands exactly once (an inline --value used to double the single row).
        Assert.True(KhamsinEngine.TryParseUtilities(["@khamsin-set --chip-scale {\n    --sm: 4px;\n}\n@utility chip-* { padding: --value(--chip-scale); }"], out var definitions, out _));
        var values = Assert.Single(Assert.Single(definitions).Values!);
        Assert.Equal("sm", values.Key);
    }

    [Fact]
    public void Child_blocks_nest_under_the_utility_selector()
    {
        var (engine, definitions) = Compile("""
            @utility ribbon {
                border-top: 2px solid currentColor;
                & > * { padding-block: 4px; }
            }
            """);

        Assert.Equal(">*", Assert.Single(definitions).ChildSelector);
        Assert.Contains(".ribbon>*{", Emit(engine, "ribbon"));
    }

    [Fact]
    public void Families_name_the_conflict_group_of_nested_utilities()
    {
        var (_, definitions) = Compile("""
            @khamsin-family chip {
                @utility chip-* { padding: --value(integer); }
            }
            """);

        Assert.Equal("chip", Assert.Single(definitions).Group);
    }

    [Fact]
    public void Engine_variables_are_declarations_not_metadata()
    {
        // The engine emits --khamsin-* CSS variables; only the exact annotation names are consumed.
        var (engine, _) = Compile("""
            @utility lamp {
                --khamsin-ring-width: 2px;
                display: block;
                --khamsin-path: lamp;
            }
            """);

        Assert.Contains(".lamp{--khamsin-ring-width:2px;display:block}", Emit(engine, "lamp"));
    }

    [Fact]
    public void Broken_sheets_report_line_numbers()
    {
        // The failing declaration is on line 2, not on the @utility header.
        Assert.False(KhamsinEngine.TryParseUtilities(["@utility broken {\n    no-placeholder\n}"], out _, out var errors));
        var error = Assert.Single(errors);
        Assert.Contains("utilities[0]: Line 2", error);

        Assert.False(KhamsinEngine.TryParseUtilities(["@utility broken-* { padding: --value(--absent); }"], out _, out errors));
        Assert.Contains(errors, e => e.Contains("unknown set"));

        Assert.False(KhamsinEngine.TryParseUtilities(["@utility broken-* { padding: --value(--not-a-token-*); }"], out _, out errors));
        Assert.Contains(errors, e => e.Contains("unknown theme namespace"));
    }

    [Theory]
    [InlineData("@utility {\n    color: red;\n}")]
    [InlineData("@khamsin-set {\n    --sm: 4px;\n}")]
    [InlineData("@khamsin-family {\n    @utility chip { padding: 4px; }\n}")]
    public void Headers_without_a_name_are_errors_not_crashes(string sheet)
    {
        Assert.False(KhamsinEngine.TryParseUtilities([sheet], out var definitions, out var errors));
        Assert.Empty(definitions);
        Assert.Contains(errors, e => e.Contains("needs a name"));
    }

    [Fact]
    public void Unclosed_comments_strings_and_blocks_are_reported()
    {
        Assert.False(KhamsinEngine.TryParseUtilities(["/* note\n@utility chip { padding: 4px; }"], out _, out var errors));
        Assert.Contains(errors, e => e.Contains("Line 1") && e.Contains("comment is never closed"));

        Assert.False(KhamsinEngine.TryParseUtilities(["@utility chip { content: \"open; }"], out _, out errors));
        Assert.Contains(errors, e => e.Contains("string literal is never closed"));

        Assert.False(KhamsinEngine.TryParseUtilities(["@utility chip {\n    padding: 4px;\n"], out _, out errors));
        Assert.Contains(errors, e => e.Contains("@utility block is never closed"));
    }

    [Fact]
    public void Invalid_metadata_is_rejected_instead_of_ignored()
    {
        Assert.False(KhamsinEngine.TryParseUtilities(["@utility chip-* { --khamsin-token: bogus; padding: --value(integer); }"], out _, out var errors));
        Assert.Contains(errors, e => e.Contains("unknown token family 'bogus'"));

        Assert.False(KhamsinEngine.TryParseUtilities(["@utility chip { --khamsin-order: soon; padding: 4px; }"], out _, out errors));
        Assert.Contains(errors, e => e.Contains("order 'soon' is not a number"));

        Assert.False(KhamsinEngine.TryParseUtilities(["@utility chip-* { --khamsin-token-index: first; padding: --value(--radius-*); }"], out _, out errors));
        Assert.Contains(errors, e => e.Contains("token index 'first' is not a number"));
    }

    [Fact]
    public void Duplicate_sets_and_rows_are_rejected()
    {
        Assert.False(KhamsinEngine.TryParseUtilities(["""
            @khamsin-set --chip-scale {
                --sm: 4px;
            }
            @khamsin-set --chip-scale {
                --lg: 12px;
            }
            """], out _, out var errors));
        Assert.Contains(errors, e => e.Contains("set '--chip-scale' is already declared"));

        Assert.False(KhamsinEngine.TryParseUtilities(["""
            @khamsin-set --chip-scale {
                --sm: 4px;
                --sm: 8px;
            }
            """], out _, out errors));
        Assert.Contains(errors, e => e.Contains("row '--sm' is declared twice"));
    }

    [Fact]
    public void Quoted_delimiters_do_not_close_blocks_or_functions()
    {
        var (_, definitions) = Compile("""
            @utility badge {
                border: 1px solid currentColor;
                & > * { content: "}"; }
            }
            @utility glyph-* { content: --value(")", "a)b"); }
            """);

        Assert.Contains("content: \"}\"", Assert.Single(definitions, d => d.Prefix == "badge").ChildDeclarations);
        Assert.Equal([")", "a)b"], Assert.Single(definitions, d => d.Prefix == "glyph").Values!.Select(v => v.Key));
    }

    [Fact]
    public void Empty_annotation_slots_are_ignored()
    {
        Assert.True(KhamsinEngine.TryParseUtilities(["@utility chip-* { padding: --value(integer); --khamsin-flags: spacing, ; --khamsin-composes: ; }"], out var definitions, out var errors), string.Join("; ", errors));
        var definition = Assert.Single(definitions);
        Assert.Equal(UtilityKind.Spacing, definition.Kind);
        Assert.Null(definition.Composes);
    }
}
