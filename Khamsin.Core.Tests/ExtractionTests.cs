using Khamsin.Extraction;

namespace Khamsin.Core.Tests;

/// <summary>
/// Covers the Razor markup scanner. C# class sets are extracted semantically by the source
/// generator through <c>[KhamsinClasses]</c>; no lexical C# scanner remains.
/// </summary>
public class ExtractionTests
{
    [Fact]
    public void Render_fragments_in_code_blocks_contribute_author_classes()
    {
        var scan = RazorSourceScanner.Scan(
            """
            <div class="gap-2">Body</div>

            @code {
                private RenderFragment Preview = @<div class="gap-8">
                    <span class="gap-10">Nested</span>
                </div>;

                private const string Escaped = "<div class=\"gap-12\">escaped</div>";
                private const string Verbatim = @"<div class=""gap-14"">verbatim</div>";
            }
            """);

        var values = scan.AuthorLiterals.Select(literal => literal.Value).ToList();

        Assert.Contains("gap-2", values);
        Assert.Contains("gap-8", values);
        Assert.Contains("gap-10", values);
        Assert.DoesNotContain("gap-12", values);
        Assert.DoesNotContain("gap-14", values);
    }

    [Fact]
    public void Razor_typeparam_directives_include_constraints()
    {
        var scan = RazorSourceScanner.Scan(
            """
            @typeparam TValue
            @typeparam TItem where TItem : class, new()
            <div class="p-4">Body</div>
            """);

        Assert.Collection(
            scan.TypeParameters,
            parameter =>
            {
                Assert.Equal("TValue", parameter.Name);
                Assert.Equal(string.Empty, parameter.Constraints);
            },
            parameter =>
            {
                Assert.Equal("TItem", parameter.Name);
                Assert.Equal("class, new()", parameter.Constraints);
            });
    }

    [Fact]
    public void Typeparam_inside_a_comment_is_ignored()
    {
        var scan = RazorSourceScanner.Scan(
            """
            @* @typeparam TIgnored *@
            <div class="p-4">Body</div>
            """);

        Assert.Empty(scan.TypeParameters);
    }

    [Fact]
    public void Interpolated_class_attributes_contribute_literal_fragments()
    {
        var scan = RazorSourceScanner.Scan(
            "<div class=\"@($\"wax-markdown mt-1 text-sm {(Grouped ? \"-mt-1\" : \"\")} sm:text-base\")\">Body</div>");

        var values = scan.AuthorLiterals.Select(literal => literal.Value).ToList();

        Assert.Contains("wax-markdown", values);
        Assert.Contains("mt-1", values);
        Assert.Contains("-mt-1", values);
        Assert.Contains("sm:text-base", values);
    }

    [Fact]
    public void Class_name_parameters_are_scanned()
    {
        var scan = RazorSourceScanner.Scan("<LucideIcon Name=\"loader-circle\" ClassName=\"animate-spin\" />");

        Assert.Contains("animate-spin", scan.AuthorLiterals.Select(literal => literal.Value));
    }

    [Fact]
    public void Component_class_parameters_are_scanned_case_insensitively()
    {
        var scan = RazorSourceScanner.Scan("""<WaxButton Class="w-full px-6">x</WaxButton>""");

        var values = scan.AuthorLiterals.Select(literal => literal.Value).ToList();

        Assert.Contains("w-full", values);
        Assert.Contains("px-6", values);
    }

    [Fact]
    public void Bound_class_attributes_resolve_member_expressions()
    {
        const string razor = @"
            @{ var stageFrame = expanded ? ""fixed top-20 z-[70]"" : ""bottom-24 sm:w-96""; }
            <div id=""stage"" class=""@stageFrame""></div>";

        var scan = RazorSourceScanner.Scan(razor);
        var values = scan.AuthorLiterals.Select(literal => literal.Value).ToList();

        Assert.Contains("z-[70]", values);
        Assert.Contains("sm:w-96", values);
        Assert.Empty(scan.References);
    }

    [Fact]
    public void Unresolved_class_references_are_reported()
    {
        var scan = RazorSourceScanner.Scan("<div class=\"@MissingClass\"></div>");

        Assert.Contains(scan.References, reference => reference.Name == "MissingClass");
    }

    [Fact]
    public void Cn_calls_in_class_attributes_contribute_author_literals()
    {
        var scan = RazorSourceScanner.Scan("""<div class="static @(Cn.Of("p-4", cond ? "flex" : "grid"))">x</div>""");

        var values = scan.AuthorLiterals.Select(literal => literal.Value).ToList();

        Assert.Contains("static", values);
        Assert.Contains("p-4", values);
        Assert.Contains("flex", values);
        Assert.Contains("grid", values);
    }

    [Fact]
    public void Cn_calls_with_embedded_quotes_and_member_chains_are_extracted()
    {
        // class="@Cn.Of("...", (open, "a", "b")).Value" — the call's raw quotes must not end
        // the attribute value, and the .Value member chain must not surface as a class token.
        const string razor = """
            <div class="@Cn.Of("px-6 pb-5 text-sm", (open, "opacity-100", "opacity-0")).Value">x</div>
            <div class="flex @Cn.Of("hover:bg-muted/40", (open, "bg-card", "bg-background")).Value items-center">y</div>
            """;

        var scan = RazorSourceScanner.Scan(razor);

        var values = scan.AuthorLiterals.Select(literal => literal.Value).ToList();
        Assert.Contains("pb-5", values);
        Assert.Contains("px-6", values);
        Assert.Contains("text-sm", values);
        Assert.Contains("opacity-100", values);
        Assert.Contains("opacity-0", values);
        Assert.Contains("flex", values);
        Assert.Contains("items-center", values);
        Assert.Contains("hover:bg-muted/40", values);
        Assert.Contains("bg-card", values);
        Assert.Contains("bg-background", values);

        Assert.DoesNotContain(scan.Literals, literal =>
            literal.Value.Contains(".Value") ||
            literal.Value.Contains("Of(") ||
            literal.Value.StartsWith('.'));
        Assert.Empty(scan.NonLiteralUsages);
    }

    [Fact]
    public void Dotted_class_references_without_a_call_stay_silent()
    {
        var scan = RazorSourceScanner.Scan("<div class=\"@current.Options.Class\"></div>");

        Assert.DoesNotContain(scan.Literals, literal => literal.Value.Contains("Options"));
        Assert.Empty(scan.References);
    }

    [Fact]
    public void Khamsin_attribute_with_cn_call_is_not_flagged_non_literal()
    {
        var scan = RazorSourceScanner.Scan("""<div Khamsin="@(Cn.Of(SomeClasses()))">x</div>""");

        Assert.Empty(scan.NonLiteralUsages);
    }
}
