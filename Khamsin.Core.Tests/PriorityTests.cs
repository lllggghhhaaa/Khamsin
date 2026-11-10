namespace Khamsin.Core.Tests;

/// <summary>
/// Style-priority checks: which rule lands later in the stylesheet when several utilities apply.
/// Class-attribute order must not matter; Tailwind's cascade decides (scale position inside a
/// family, more-specific properties after their shorthand, breakpoints above state variants).
/// </summary>
public class PriorityTests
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

    private static void AssertLandsLater(string css, string winner, string loser)
    {
        Assert.True(
            css.IndexOf("." + winner + "{", StringComparison.Ordinal) > css.IndexOf("." + loser + "{", StringComparison.Ordinal),
            $"Expected .{winner} after .{loser} in: {css}");
    }

    [Theory]
    [InlineData("p-2", "p-10")]
    [InlineData("ml-2", "ml-12")]
    [InlineData("text-xs", "text-2xl")]
    [InlineData("text-sm", "text-lg")]
    [InlineData("font-medium", "font-black")]
    [InlineData("shadow-sm", "shadow-xl")]
    [InlineData("rounded-lg", "rounded-full")]
    [InlineData("opacity-50", "opacity-100")]
    [InlineData("z-10", "z-50")]
    [InlineData("order-1", "order-12")]
    public void Scale_position_decides_within_a_family(string smaller, string larger)
    {
        AssertLandsLater(Css(smaller, larger), larger, smaller);
        AssertLandsLater(Css(larger, smaller), larger, smaller);
    }

    [Theory]
    [InlineData("w-4", "w-[280px]")]
    [InlineData("w-96", "w-full")]
    public void Non_scale_values_land_after_scale_values(string scale, string other)
    {
        var winner = other[0] == 'w' && other[1] == '-' && other[2] == '[' ? "w-\\[280px\\]" : other;
        AssertLandsLater(Css(scale, other), winner, scale);
        AssertLandsLater(Css(other, scale), winner, scale);
    }

    [Fact]
    public void Negatives_trail_their_positive_form()
    {
        AssertLandsLater(Css("ml-2", "-ml-2"), "-ml-2", "ml-2");
        AssertLandsLater(Css("-ml-2", "ml-2"), "-ml-2", "ml-2");
    }

    [Fact]
    public void Shorthand_lands_before_its_longhands()
    {
        var css = Css("p-4", "px-2", "pt-1", "pl-3");
        AssertLandsLater(css, "px-2", "p-4");
        AssertLandsLater(css, "pt-1", "px-2");
        AssertLandsLater(css, "pl-3", "pt-1");
    }

    [Fact]
    public void Responsive_variants_cascade_above_state_variants()
    {
        var css = Css("hover:bg-ocean-600", "md:bg-ink-900");
        AssertLandsLater(css, "md\\:bg-ink-900", "hover\\:bg-ocean-600");

        // Tailwind v4 orders dark after the named breakpoints.
        var withDark = Css("dark:hidden", "md:flex");
        AssertLandsLater(withDark, "dark\\:hidden", "md\\:flex");
    }

    [Fact]
    public void Responsive_variants_cascade_above_group_and_peer_variants()
    {
        var css = Css("group-hover:bg-ocean-600", "2xl:bg-ink-900");
        AssertLandsLater(css, "\\32 xl\\:bg-ink-900", "group-hover\\:bg-ocean-600");

        var withPeer = Css("peer-checked:bg-ocean-600", "lg:bg-ink-900");
        AssertLandsLater(withPeer, "lg\\:bg-ink-900", "peer-checked\\:bg-ocean-600");
    }

    [Fact]
    public void Breakpoints_keep_ascending_width_order()
    {
        var css = Css("sm:bg-ink-900", "lg:bg-ink-900");
        AssertLandsLater(css, "lg\\:bg-ink-900", "sm\\:bg-ink-900");
    }

    [Fact]
    public void Container_queries_cascade_above_breakpoints()
    {
        var css = Css("md:flex", "@sm:grid");
        AssertLandsLater(css, "\\@sm\\:grid", "md\\:flex");
    }
}
