using Khamsin.Extraction;

namespace Khamsin.Core.Tests;

/// <summary>
/// Regressions found by auditing a generated stylesheet against the classes an application
/// renders: arbitrary grid tracks, bare z-index numbers, dynamic spacing steps, the group-open
/// variant, composed class references, and the utility-shaped typo diagnostic hook.
/// </summary>
public class GapRegressionTests
{
    private static string Css(params string[] classes)
    {
        var parsed = new List<ParsedClass>();
        foreach (var token in classes)
        {
            Assert.True(KhamsinEngine.Default.TryParse(token, out var parsedClass, out var error), error?.Message);
            parsed.Add(parsedClass);
        }

        return CssEmitter.Emit(parsed, Theme.Default, includeTheme: false);
    }

    [Fact]
    public void Grid_track_arbitrary_values_replace_the_whole_value()
    {
        var css = Css("grid-cols-[minmax(0,1fr)_230px]", "grid-rows-[auto_1fr]");
        Assert.Contains(".grid-cols-\\[minmax\\(0\\,1fr\\)_230px\\]{grid-template-columns:minmax(0,1fr) 230px}", css);
        Assert.Contains(".grid-rows-\\[auto_1fr\\]{grid-template-rows:auto 1fr}", css);
        Assert.DoesNotContain("repeat(minmax", css);
    }

    [Fact]
    public void Grid_tracks_accept_bare_counts_beyond_the_named_steps()
    {
        Assert.Contains(".grid-cols-15{grid-template-columns:repeat(15,minmax(0,1fr))}", Css("grid-cols-15"));
        Assert.Contains(".grid-rows-9{grid-template-rows:repeat(9,minmax(0,1fr))}", Css("grid-rows-9"));
    }

    [Fact]
    public void Z_index_accepts_bare_numbers_beyond_the_named_steps()
    {
        var css = Css("z-1", "z-44", "z-95", "z-auto");
        Assert.Contains(".z-1{z-index:1}", css);
        Assert.Contains(".z-44{z-index:44}", css);
        Assert.Contains(".z-95{z-index:95}", css);
        Assert.Contains(".z-auto{z-index:auto}", css);
    }

    [Fact]
    public void Spacing_accepts_any_canonical_multiple_of_the_base_scale()
    {
        var css = Css("w-42", "max-h-128", "min-h-120", "max-w-105", "gap-4.5", "-ml-42");
        Assert.Contains(".w-42{width:calc(var(--spacing) * 42)}", css);
        Assert.Contains(".max-h-128{max-height:calc(var(--spacing) * 128)}", css);
        Assert.Contains(".min-h-120{min-height:calc(var(--spacing) * 120)}", css);
        Assert.Contains(".max-w-105{max-width:calc(var(--spacing) * 105)}", css);
        Assert.Contains(".gap-4\\.5{gap:calc(var(--spacing) * 4.5)}", css);
        Assert.Contains(".-ml-42{margin-left:calc(var(--spacing) * -42)}", css);
    }

    [Fact]
    public void Spacing_rejects_non_canonical_numbers()
    {
        Assert.False(KhamsinEngine.Default.TryParse("w-07", out _, out _));
        Assert.False(KhamsinEngine.Default.TryParse("w-1e3", out _, out _));
        Assert.False(KhamsinEngine.Default.TryParse("w-.5", out _, out _));
        Assert.False(KhamsinEngine.Default.TryParse("w-4.", out _, out _));
        Assert.False(KhamsinEngine.Default.TryParse("w-1.2.3", out _, out _));
    }

    [Fact]
    public void Group_open_targets_open_group_containers()
    {
        var css = Css("group-open:hidden");
        Assert.Contains(".group[open] .group-open\\:hidden{display:none}", css);
    }

    [Fact]
    public void Named_group_open_and_negated_forms_resolve()
    {
        var css = Css("group-open/details:hidden", "not-open:hidden");
        // Tailwind folds adjacent rules with identical declarations into one selector list.
        Assert.Contains(".group\\/details[open] .group-open\\/details\\:hidden", css);
        Assert.Contains(".not-open\\:hidden:not([open])", css);
        Assert.Contains("{display:none}", css);
    }

    [Fact]
    public void Translate_z_accepts_negative_values_like_the_other_axes()
    {
        Assert.Contains(".-translate-z-6{--khamsin-translate-z:calc(var(--spacing) * -6);", Css("-translate-z-6"));
    }

    [Fact]
    public void Utility_shaped_tokens_are_recognised_but_author_names_are_not()
    {
        var engine = KhamsinEngine.Default;
        Assert.True(engine.IsUtilityShaped("bg-yellow-500/10"));
        Assert.True(engine.IsUtilityShaped("hover:border-primary/40"));
        Assert.True(engine.IsUtilityShaped("grid-cols-[what]"));
        Assert.True(engine.IsUtilityShaped("mb-typo-value"));
        Assert.True(engine.IsUtilityShaped("!w-[min(560px,calc(100vw-32px))]"));

        // Author/component class names and bare prefix words stay undiagnosed.
        Assert.False(engine.IsUtilityShaped("emoji-tabs"));
        Assert.False(engine.IsUtilityShaped("voice-share-stage"));
        Assert.False(engine.IsUtilityShaped("Accepted:"));
        Assert.False(engine.IsUtilityShaped("max-age"));
        Assert.False(engine.IsUtilityShaped("text"));
        Assert.False(engine.IsUtilityShaped("from"));
        Assert.False(engine.IsUtilityShaped("hover:"));
        Assert.False(engine.IsUtilityShaped("chevron-down"));
    }

    [Fact]
    public void Class_references_inside_interpolation_holes_and_methods_are_chased()
    {
        const string razor = """
            <div class="@CardClass(theme)"></div>

            @code {
                private bool Compact { get; set; }

                private string TileRadius => Compact
                    ? "rounded-[calc(var(--radius)-8px)]"
                    : "rounded-[calc(var(--radius)-4px)]";

                private string CardClass(string theme) =>
                    $"group aspect-[3/4] {TileRadius} {theme}";
            }
            """;

        var scan = RazorSourceScanner.Scan(razor);
        var tokens = scan.AuthorLiterals.Select(literal => literal.Value).ToList();
        Assert.Contains("rounded-[calc(var(--radius)-8px)]", tokens);
        Assert.Contains("rounded-[calc(var(--radius)-4px)]", tokens);
        Assert.Contains("aspect-[3/4]", tokens);
    }

    [Fact]
    public void Chasing_stops_on_reference_cycles()
    {
        const string razor = """
            <div class="@Left"></div>

            @code {
                private string Left => $"{Right}";
                private string Right => $"{Left}";
            }
            """;

        var scan = RazorSourceScanner.Scan(razor);
        Assert.NotNull(scan.AuthorLiterals);
    }
}
