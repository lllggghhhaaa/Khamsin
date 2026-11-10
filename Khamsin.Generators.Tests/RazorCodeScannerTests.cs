using Microsoft.CodeAnalysis;

using Xunit;

namespace Khamsin.Generators.Tests;

/// <summary>
/// Razor <c>@code</c>/<c>@functions</c> blocks are invisible to the Roslyn generator because the
/// Razor compiler has not run yet. These tests feed Razor as an additional file only, so a class
/// that reaches the manifest can only have come from the text-level code-block scanner.
/// </summary>
public class RazorCodeScannerTests
{
    private const string RazorPath = @"C:\proj\Components\Home.razor";

    [Fact]
    public void Cn_in_razor_code_block_extracts_literals_consts_and_branches()
    {
        const string razor = """
            <div class="p-4">Home</div>

            @code {
                private const string Base = "inline-flex items-center gap-2";

                private string CssClass => Cn.Of(
                    Base,
                    IsActive ? "bg-primary" : "bg-muted",
                    $"{Prefix}-4",
                    Cn.Of("rounded-xl")).Value;

                private const string Prefix = "m";
            }
            """;

        var (result, _, _) = GeneratorHarness.Run([(RazorPath, razor)]);
        var manifest = Generated(result);

        Assert.Contains("inline-flex", manifest);
        Assert.Contains("items-center", manifest);
        Assert.Contains("gap-2", manifest);
        Assert.Contains("bg-primary", manifest);
        Assert.Contains("bg-muted", manifest);
        Assert.Contains("m-4", manifest);
        Assert.Contains("rounded-xl", manifest);
    }

    [Fact]
    public void Kx_variant_and_when_in_razor_code_block_extract_literals()
    {
        const string razor = """
            <div class="p-4">Home</div>

            @code {
                private KhamsinClass SizeClass => Kx.Variant(Size,
                    (WaxSize.Small, "h-7 w-7"),
                    (WaxSize.Medium, "h-8 w-8 text-sm"));

                private KhamsinClass Position => Kx.When(Open, "top-1 left-8", "top-1 left-1");
            }
            """;

        var (result, _, _) = GeneratorHarness.Run([(RazorPath, razor)]);
        var manifest = Generated(result);

        Assert.Contains("h-7", manifest);
        Assert.Contains("w-7", manifest);
        Assert.Contains("h-8", manifest);
        Assert.Contains("w-8", manifest);
        Assert.Contains("text-sm", manifest);
        Assert.Contains("top-1", manifest);
        Assert.Contains("left-8", manifest);
        Assert.Contains("left-1", manifest);
    }

    [Fact]
    public void KhamsinClasses_members_in_razor_code_block_are_evaluated()
    {
        const string razor = """
            <div class="p-4">Home</div>

            @code {
                private const string Shared = "text-primary";
                private const string Gap = "4";

                [KhamsinClasses]
                private static readonly KhamsinClass Literal = "bg-primary font-semibold";

                [KhamsinClasses]
                private static readonly KhamsinClass Composed = Shared + " hover:bg-muted";

                [KhamsinClasses]
                private static KhamsinClass Branches => Open ? "opacity-40" : "cursor-pointer";

                [KhamsinClasses]
                private static KhamsinClass Interpolated => $"gap-{Gap}";
            }
            """;

        var (result, _, _) = GeneratorHarness.Run([(RazorPath, razor)]);
        var manifest = Generated(result);

        Assert.Contains("bg-primary", manifest);
        Assert.Contains("font-semibold", manifest);
        Assert.Contains("text-primary", manifest);
        Assert.Contains("hover:bg-muted", manifest);
        Assert.Contains("opacity-40", manifest);
        Assert.Contains("cursor-pointer", manifest);
        Assert.Contains("gap-4", manifest);
    }

    [Fact]
    public void Braces_in_strings_comments_and_interpolation_do_not_end_the_block()
    {
        const string razor = """
            <div class="p-4">Home</div>

            @code {
                // A comment with a closing brace: }
                private const string Closed = "}";
                private const string Opened = "{";

                /* And a block comment with both: { } */
                private string Classes => Cn.Of("top-1").Value;

                private string Later => Cn.Of("left-1").Value;
            }
            """;

        var (result, _, _) = GeneratorHarness.Run([(RazorPath, razor)]);
        var manifest = Generated(result);

        Assert.Contains("top-1", manifest);
        Assert.Contains("left-1", manifest);
    }

    [Fact]
    public void Functions_block_is_scanned_like_code()
    {
        const string razor = """
            <div class="p-4">Home</div>

            @functions {
                private string CssClass => Cn.Of("border-b-2", "-mb-px").Value;
            }
            """;

        var (result, _, _) = GeneratorHarness.Run([(RazorPath, razor)]);
        var manifest = Generated(result);

        Assert.Contains("border-b-2", manifest);
        Assert.Contains("-mb-px", manifest);
    }

    [Fact]
    public void Nested_helper_class_members_are_not_attached_to_the_component()
    {
        const string razor = """
            <div class="p-4">Home</div>

            @code {
                private sealed class Helper
                {
                    [KhamsinClasses]
                    private static readonly KhamsinClass Hidden = "w-96";
                }
            }
            """;

        var (result, _, _) = GeneratorHarness.Run([(RazorPath, razor)]);
        var manifest = Generated(result);

        Assert.DoesNotContain("w-96", manifest);
    }

    private static string Generated(GeneratorDriverRunResult result)
        => result.GeneratedTrees
            .Select(tree => tree.ToString())
            .Single(source => source.Contains("partial class Home", StringComparison.Ordinal));
}
