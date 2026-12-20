using Khamsin.Extraction;

namespace Khamsin.Core.Tests;

/// <summary>
/// Regressions from a codebase audit: math spacing inside calc(), negative arbitrary values,
/// em breakpoint ordering, container-query labels, underscore decoding in nth/not variants,
/// arbitrary property names and partial tokens glued to interpolation holes.
/// </summary>
public class AuditFixTests
{
    private static string Css(KhamsinEngine engine, params string[] classes)
    {
        var parsed = new List<ParsedClass>();
        foreach (var token in classes)
        {
            Assert.True(engine.TryParse(token, out var parsedClass, out var error), error?.Message);
            parsed.Add(parsedClass);
        }

        return CssEmitter.Emit(parsed, engine.Theme, includeTheme: false);
    }

    private static string Css(params string[] classes) => Css(KhamsinEngine.Default, classes);

    [Theory]
    [InlineData("h-[calc(100vh-var(--header-height))]", "height:calc(100vh - var(--header-height))")]
    [InlineData("pt-[calc(env(safe-area-inset-top)+1rem)]", "padding-top:calc(env(safe-area-inset-top) + 1rem)")]
    [InlineData("p-[max(1rem,env(safe-area-inset-left))]", "padding:max(1rem,env(safe-area-inset-left))")]
    [InlineData("w-[calc(100%-1rem)]", "width:calc(100% - 1rem)")]
    [InlineData("w-[calc(-1px-2px)]", "width:calc(-1px - 2px)")]
    [InlineData("w-[calc(1px*-1)]", "width:calc(1px*-1)")]
    [InlineData("w-[calc(1e-3px+1px)]", "width:calc(1e-3px + 1px)")]
    [InlineData("w-[min(100%,calc(50vw-2rem))]", "width:min(100%,calc(50vw - 2rem))")]
    [InlineData("rounded-[calc(var(--radius)-4px)]", "border-radius:calc(var(--radius) - 4px)")]
    public void Math_spacing_separates_operators_but_not_identifier_dashes(string token, string declaration)
        => Assert.Contains("{" + declaration + "}", Css(token));

    [Theory]
    [InlineData("-rotate-[45deg]", "rotate:calc(45deg * -1)")]
    [InlineData("-rotate-(--angle)", "rotate:calc(var(--angle) * -1)")]
    [InlineData("-rotate-45", "rotate:calc(45deg * -1)")]
    public void Negative_arbitrary_and_variable_values_negate_through_calc(string token, string declaration)
    {
        var css = Css(token);
        Assert.Contains("{" + declaration + "}", css);
        Assert.DoesNotContain("calc([", css, StringComparison.Ordinal);
        Assert.DoesNotContain("calc((", css, StringComparison.Ordinal);
    }

    [Fact]
    public void Em_breakpoints_sort_by_width_not_by_name()
    {
        Assert.True(KhamsinConfig.TryParse(
            """{ "breakpoints": { "zz": "30em", "aa": "62em" } }""", out var config, out var errors),
            string.Join("; ", errors));
        var engine = new KhamsinEngine(config!.ToTheme());

        var css = Css(engine, "zz:flex", "aa:grid");

        Assert.True(css.IndexOf(".aa\\:grid{", StringComparison.Ordinal) > css.IndexOf(".zz\\:flex{", StringComparison.Ordinal),
            $"The wider em breakpoint must cascade later: {css}");
    }

    [Theory]
    [InlineData("@min-[400px]/a{}:p-4")]
    [InlineData("@max-[400px]/a;b:p-4")]
    public void Arbitrary_container_queries_reject_invalid_labels(string token)
        => Assert.False(KhamsinEngine.Default.TryParse(token, out _, out _));

    [Fact]
    public void Arbitrary_container_queries_keep_valid_labels_and_slashes_inside_brackets()
    {
        Assert.Contains("@container card (min-width:400px)", Css("@min-[400px]/card:p-4"));
        Assert.Contains("@container (min-width:calc(100px/2))", Css("@min-[calc(100px/2)]:p-4"));
    }

    [Fact]
    public void Nth_and_not_variants_decode_underscores()
    {
        Assert.Contains(":nth-child(2n + 1){", Css("nth-[2n_+_1]:p-4"));
        Assert.Contains(":not(.a .b){", Css("not-[.a_.b]:p-4"));
    }

    [Theory]
    [InlineData("[-:1]")]
    [InlineData("[-1:1]")]
    public void Arbitrary_property_requires_a_property_name(string token)
        => Assert.False(KhamsinEngine.Default.TryParse(token, out _, out _));

    [Theory]
    [InlineData("[-webkit-line-clamp:3]", "-webkit-line-clamp:3")]
    [InlineData("[--panel-gap:2rem]", "--panel-gap:2rem")]
    public void Arbitrary_property_accepts_vendor_and_custom_properties(string token, string declaration)
        => Assert.Contains("{" + declaration + "}", Css(token));

    [Fact]
    public void Tokens_glued_to_interpolation_holes_are_not_extracted()
    {
        var scan = RazorSourceScanner.Scan("<div class=\"@($\"p-{size} mt-2 {gap}-4 flex\")\"></div>");
        var tokens = scan.AuthorLiterals.Select(static literal => literal.Value).ToList();

        Assert.Contains("mt-2", tokens);
        Assert.Contains("flex", tokens);
        Assert.DoesNotContain("p-", tokens);
        Assert.DoesNotContain("-4", tokens);
    }

    [Fact]
    public void Whitespace_separated_interpolation_holes_keep_their_neighbours()
    {
        var scan = RazorSourceScanner.Scan("<div class=\"@($\"p-4 {Extra} mt-2\")\"></div>");
        var tokens = scan.AuthorLiterals.Select(static literal => literal.Value).ToList();

        Assert.Contains("p-4", tokens);
        Assert.Contains("mt-2", tokens);
    }
}
