namespace Khamsin.Core.Tests;

/// <summary>
/// The default theme follows Tailwind CSS v4.1.18: its palette, the v4 radius/shadow/blur scales
/// (including the deprecated bare forms), and group/peer variants over any selector state.
/// </summary>
public class TailwindDefaultsTests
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

    private static string Variable(string name)
    {
        foreach (var pair in Theme.Default.CssVariables)
            if (pair.Key == name)
                return pair.Value;

        throw new Xunit.Sdk.XunitException($"Theme variable {name} is missing.");
    }

    [Theory]
    [InlineData("red")]
    [InlineData("orange")]
    [InlineData("amber")]
    [InlineData("yellow")]
    [InlineData("lime")]
    [InlineData("green")]
    [InlineData("emerald")]
    [InlineData("teal")]
    [InlineData("cyan")]
    [InlineData("sky")]
    [InlineData("blue")]
    [InlineData("indigo")]
    [InlineData("violet")]
    [InlineData("purple")]
    [InlineData("fuchsia")]
    [InlineData("pink")]
    [InlineData("rose")]
    [InlineData("slate")]
    [InlineData("gray")]
    [InlineData("zinc")]
    [InlineData("neutral")]
    [InlineData("stone")]
    public void Every_tailwind_color_family_has_all_shades(string family)
    {
        foreach (var shade in new[] { 50, 100, 200, 300, 400, 500, 600, 700, 800, 900, 950 })
            Assert.True(Theme.Default.IsKnownColor($"{family}-{shade}"), $"{family}-{shade}");
    }

    [Theory]
    [InlineData("--color-red-500", "oklch(63.7% 0.237 25.331)")]
    [InlineData("--color-blue-600", "oklch(54.6% 0.245 262.881)")]
    [InlineData("--color-amber-500", "oklch(76.9% 0.188 70.08)")]
    [InlineData("--color-neutral-950", "oklch(14.5% 0 0)")]
    [InlineData("--color-white", "#fff")]
    [InlineData("--color-black", "#000")]
    public void Palette_values_match_tailwind(string name, string value)
        => Assert.Equal(value, Variable(name));

    [Fact]
    public void Khamsin_ramps_stay_available()
    {
        Assert.True(Theme.Default.IsKnownColor("ink-900"));
        Assert.True(Theme.Default.IsKnownColor("ocean-600"));
        Assert.Contains(".bg-blue-500\\/50{background-color:color-mix(in oklab,var(--color-blue-500) 50%,transparent)}", Css("bg-blue-500/50"));
    }

    [Theory]
    [InlineData("--radius-xs", "0.125rem")]
    [InlineData("--radius-sm", "0.25rem")]
    [InlineData("--radius", "0.25rem")]
    [InlineData("--radius-4xl", "2rem")]
    [InlineData("--shadow-2xs", "0 1px rgb(0 0 0 / 0.05)")]
    [InlineData("--shadow-xs", "0 1px 2px 0 rgb(0 0 0 / 0.05)")]
    [InlineData("--shadow-sm", "0 1px 3px 0 rgb(0 0 0 / 0.1),0 1px 2px -1px rgb(0 0 0 / 0.1)")]
    [InlineData("--shadow", "0 1px 3px 0 rgb(0 0 0 / 0.1),0 1px 2px -1px rgb(0 0 0 / 0.1)")]
    [InlineData("--text-sm--line-height", "calc(1.25/0.875)")]
    public void Scales_follow_tailwind_v4(string name, string value)
        => Assert.Equal(value, Variable(name));

    [Theory]
    [InlineData("rounded", "border-radius:var(--radius)")]
    [InlineData("rounded-xs", "border-radius:var(--radius-xs)")]
    [InlineData("rounded-4xl", "border-radius:var(--radius-4xl)")]
    [InlineData("rounded-t", "border-start-start-radius:var(--radius);border-start-end-radius:var(--radius)")]
    [InlineData("blur-xs", "--khamsin-blur:blur(4px)")]
    [InlineData("blur-sm", "--khamsin-blur:blur(8px)")]
    [InlineData("blur", "--khamsin-blur:blur(8px)")]
    [InlineData("drop-shadow-xs", "drop-shadow(0 1px 1px var(--khamsin-drop-shadow-color,rgb(0 0 0 / 0.05)))")]
    [InlineData("drop-shadow-sm", "drop-shadow(0 1px 2px var(--khamsin-drop-shadow-color,rgb(0 0 0 / 0.15)))")]
    public void V4_scale_names_and_bare_forms_bind(string token, string declaration)
        => Assert.Contains(declaration, Css(token));

    [Theory]
    [InlineData("shadow", "box-shadow:var(--shadow)")]
    [InlineData("shadow-2xs", "box-shadow:var(--shadow-2xs)")]
    [InlineData("shadow-xs", "box-shadow:var(--shadow-xs)")]
    public void Shadow_scale_names_and_bare_form_bind(string token, string declaration)
        => Assert.Contains(declaration, Css(token));

    [Fact]
    public void Shadow_sorts_before_ring_like_tailwind()
    {
        var css = Css("ring-2", "shadow-md");
        Assert.True(css.IndexOf(".shadow-md{", StringComparison.Ordinal) < css.IndexOf(".ring-2{", StringComparison.Ordinal), css);
    }

    [Theory]
    [InlineData("group-disabled:flex", ".group:disabled .group-disabled\\:flex{")]
    [InlineData("group-first:flex", ".group:first-child .group-first\\:flex{")]
    [InlineData("group-aria-expanded:flex", ".group[aria-expanded=\"true\"] .group-aria-expanded\\:flex{")]
    [InlineData("group-data-open:flex", ".group[data-open] .group-data-open\\:flex{")]
    [InlineData("group-not-hover:flex", ".group:not(:hover) .group-not-hover\\:flex{")]
    [InlineData("group-[.is-open]:flex", ".group:is(.is-open) .group-\\[\\.is-open\\]\\:flex{")]
    [InlineData("group-disabled/card:flex", ".group\\/card:disabled .group-disabled\\/card\\:flex{")]
    [InlineData("peer-placeholder-shown:flex", ".peer:placeholder-shown ~ .peer-placeholder-shown\\:flex{")]
    [InlineData("peer-invalid:flex", ".peer:invalid ~ .peer-invalid\\:flex{")]
    [InlineData("peer-not-placeholder-shown:flex", ".peer:not(:placeholder-shown) ~ .peer-not-placeholder-shown\\:flex{")]
    [InlineData("peer-[&:nth-child(2)]:flex", ".peer:nth-child(2) ~ .peer-\\[\\&\\:nth-child\\(2\\)\\]\\:flex{")]
    [InlineData("not-placeholder-shown:flex", ".not-placeholder-shown\\:flex:not(:placeholder-shown){")]
    [InlineData("not-data-open:flex", ".not-data-open\\:flex:not([data-open]){")]
    public void Group_and_peer_accept_any_selector_state(string token, string selector)
        => Assert.Contains(selector, Css(token));

    [Fact]
    public void Group_hover_keeps_its_hover_media_guard()
        => Assert.Contains("@media (hover:hover){.group\\/card:hover .group-hover\\/card\\:flex{", Css("group-hover/card:flex"));

    [Theory]
    [InlineData("group-before:flex")]
    [InlineData("peer-placeholder:flex")]
    [InlineData("group-md:flex")]
    [InlineData("group-dark:flex")]
    [InlineData("group-group-hover:flex")]
    [InlineData("group-explode:flex")]
    public void Group_and_peer_reject_states_that_cannot_move_to_the_marker(string token)
        => Assert.False(KhamsinEngine.Default.TryParse(token, out _, out _));
}
