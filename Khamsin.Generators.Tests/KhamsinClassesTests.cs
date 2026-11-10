using Xunit;

namespace Khamsin.Generators.Tests;

/// <summary>
/// Covers semantic <c>[KhamsinClasses]</c> extraction: literals of every string form,
/// compile-time composition, references, partial/private members, diagnostics and the merge with
/// Razor component markup.
/// </summary>
public sealed class KhamsinClassesTests
{
    private const string ComponentPath = @"C:\proj\Components\Widget.razor";

    [Fact]
    public void Extracts_every_static_string_form()
    {
        var extra = Source(""""
            internal static class Styles
            {
                private const string Size = "sm";

                [KhamsinClasses] internal const string Constant = "p-1";
                [KhamsinClasses] internal static readonly string Literal = "p-2";
                [KhamsinClasses] internal static readonly string Verbatim = @"p-3 rounded-lg";
                [KhamsinClasses] internal static readonly string Raw = """
                    p-4 bg-ink-50
                    """;
                [KhamsinClasses] internal static readonly string Concatenated = "px-" + "2";
                [KhamsinClasses] internal static readonly string Interpolated = $"text-{Size}";
                [KhamsinClasses] internal static readonly string Ternary = Enabled ? "flex" : "grid";
                [KhamsinClasses] internal static readonly string Coalesced = Optional ?? "block";

                private static readonly bool Enabled = true;
                private const string? Optional = null;
            }
            """");

        var (_, assembly) = Run(extra);
        AssertClasses(assembly, "p-1", "p-2", "p-3", "rounded-lg", "p-4", "bg-ink-50",
            "px-2", "text-sm", "flex", "grid", "block");
    }

    [Fact]
    public void Extracts_annotated_and_constant_references()
    {
        var extra = Source("""
            internal static class Styles
            {
                private const string Spacing = "p-4";

                [KhamsinClasses] private static readonly string Base = "rounded-lg";
                [KhamsinClasses] private static readonly string Composed = Base + " " + Spacing;

                [KhamsinClasses] internal static string Pair => Base + " shadow-md";

                private static string Ignored() => "not-a-class";
            }
            """);

        var (_, assembly) = Run(extra);
        AssertClasses(assembly, "rounded-lg", "p-4", "shadow-md");
        Assert.DoesNotContain("not-a-class", assembly, StringComparison.Ordinal);
    }

    [Fact]
    public void Supports_private_public_static_and_instance_members()
    {
        var extra = Source("""
            internal sealed class ThemeClasses
            {
                [KhamsinClasses] private readonly string _private = "p-1";
                [KhamsinClasses] public string Public { get; } = "p-2";
                [KhamsinClasses] internal static string Static => "p-3";
                [KhamsinClasses] internal string Instance => "p-4";
            }
            """);

        var (_, assembly) = Run(extra);
        AssertClasses(assembly, "p-1", "p-2", "p-3", "p-4");
    }

    [Fact]
    public void Partial_classes_merge_their_members()
    {
        var extra = Source("""
            internal static partial class Part
            {
                [KhamsinClasses] private static readonly string First = "p-1";
            }

            internal static partial class Part
            {
                [KhamsinClasses] private static readonly string Second = "p-2";
            }
            """);

        var (_, assembly) = Run(extra);
        AssertClasses(assembly, "p-1", "p-2");
        Assert.Equal(1, CountOccurrences(assembly, "assembly: global::Khamsin.KhamsinManifestAttribute"));
    }

    [Fact]
    public void Razor_component_code_behind_attribute_merges_with_markup()
    {
        const string razor = """
            <section class="p-4 bg-ink-50">Body</section>
            """;

        var extra = Source("""
            public partial class Widget : global::Microsoft.AspNetCore.Components.ComponentBase
            {
                [KhamsinClasses] private static readonly string Defaults = "rounded-lg";
            }
            """);

        var (result, _, diagnostics) = GeneratorHarness.Run(new[] { (ComponentPath, razor) }, extra);
        Assert.Empty(diagnostics.Where(diagnostic =>
            diagnostic.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));
        var manifest = result.GeneratedTrees.Select(tree => tree.ToString())
            .Single(source => source.Contains("partial class Widget", StringComparison.Ordinal));

        Assert.Contains("p-4", manifest, StringComparison.Ordinal);
        Assert.Contains("bg-ink-50", manifest, StringComparison.Ordinal);
        Assert.Contains("rounded-lg", manifest, StringComparison.Ordinal);
    }

    [Fact]
    public void Dynamic_member_reports_khm008_and_contributes_no_classes()
    {
        var extra = Source("""
            internal static class Styles
            {
                [KhamsinClasses] internal static readonly string Dynamic = Runtime();

                private static string Runtime() => "p-4";
            }
            """);

        var (result, _, diagnostics) = GeneratorHarness.Run(Array.Empty<(string, string)>(), extra);

        var diagnostic = Assert.Single(diagnostics, item => item.Id == "KHM008");
        Assert.Contains("Runtime()", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.DoesNotContain(
            result.GeneratedTrees.Select(tree => tree.ToString()),
            source => source.Contains("Classes=\"p-4", StringComparison.Ordinal));
    }

    [Fact]
    public void Cyclic_references_report_khm008_without_recursing()
    {
        var extra = Source("""
            internal static class Styles
            {
                [KhamsinClasses] internal static readonly string A = B;
                [KhamsinClasses] internal static readonly string B = A;
            }
            """);

        var (_, _, diagnostics) = GeneratorHarness.Run([], extra);

        Assert.Contains(diagnostics, item => item.Id == "KHM008");
    }

    private static string Source(string members)
        => $$"""
             using Khamsin;
             {{GeneratorHarness.Components}}

             namespace Sample.Components
             {{{members}}}
             """;

    private static (Microsoft.CodeAnalysis.GeneratorDriverRunResult Result, string Assembly) Run(
        string extra,
        params (string Path, string Text)[] razorFiles)
    {
        var (result, output, diagnostics) = GeneratorHarness.Run(razorFiles, extra);
        Assert.Empty(diagnostics.Where(diagnostic =>
            diagnostic.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));
        var compilationErrors = output.GetDiagnostics()
            .Where(diagnostic => diagnostic.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
            .ToArray();
        Assert.True(compilationErrors.Length == 0, string.Join(Environment.NewLine, compilationErrors.Select(error => error.ToString())));

        var assembly = Assert.Single(
            result.GeneratedTrees.Select(tree => tree.ToString()),
            source => source.Contains("assembly: global::Khamsin.KhamsinManifestAttribute", StringComparison.Ordinal));
        return (result, assembly);
    }

    private static void AssertClasses(string assembly, params string[] classes)
    {
        foreach (var value in classes)
            Assert.Contains(value, assembly, StringComparison.Ordinal);
    }

    private static int CountOccurrences(string text, string value)
    {
        var count = 0;
        var index = 0;
        while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += value.Length;
        }

        return count;
    }
}
