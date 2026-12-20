namespace Khamsin.Core.Tests;

/// <summary>Coverage for the order utility: fixed keywords plus any bare number, negative included.</summary>
public class OrderTests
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
    public void Emits_keyword_and_number_forms()
    {
        Assert.Equal("@layer utilities{.order-first{order:-9999}}", Css("order-first"));
        Assert.Equal("@layer utilities{.order-last{order:9999}}", Css("order-last"));
        Assert.Equal("@layer utilities{.order-none{order:0}}", Css("order-none"));
        Assert.Equal("@layer utilities{.order-1{order:1}}", Css("order-1"));
        Assert.Equal("@layer utilities{.order-12{order:12}}", Css("order-12"));
    }

    [Fact]
    public void Accepts_any_bare_number()
    {
        Assert.Equal("@layer utilities{.order-0{order:0}}", Css("order-0"));
        Assert.Equal("@layer utilities{.order-13{order:13}}", Css("order-13"));
        Assert.Equal("@layer utilities{.order-99{order:99}}", Css("order-99"));
    }

    [Fact]
    public void Accepts_negative_numbers_without_calc()
    {
        Assert.Equal("@layer utilities{.-order-1{order:-1}}", Css("-order-1"));
        Assert.Equal("@layer utilities{.-order-13{order:-13}}", Css("-order-13"));
    }

    [Fact]
    public void Rejects_non_canonical_numbers_and_unknown_keywords()
    {
        Assert.False(KhamsinEngine.Default.TryParse("order-01", out _, out _));
        Assert.False(KhamsinEngine.Default.TryParse("order-full", out _, out _));
        Assert.False(KhamsinEngine.Default.TryParse("order--3", out _, out _));
    }

    [Fact]
    public void Variant_and_arbitrary_forms_still_work()
    {
        Assert.Equal("@layer utilities{@media (min-width:48rem){.md\\:order-first{order:-9999}}}", Css("md:order-first"));
        Assert.Equal("@layer utilities{.order-\\[5\\]{order:5}}", Css("order-[5]"));
    }

    [Fact]
    public void Unit_bearing_negative_enums_keep_the_calc_form()
    {
        Assert.Equal("@layer utilities{.-rotate-45{rotate:calc(45deg * -1)}}", Css("-rotate-45"));
        Assert.Equal("@layer utilities{.-skew-x-3{--khamsin-skew-x:skewX(calc(3deg * -1));transform:var(--khamsin-rotate-x,) var(--khamsin-rotate-y,) var(--khamsin-rotate-z,) var(--khamsin-skew-x,) var(--khamsin-skew-y,)}}", Css("-skew-x-3"));
    }
}
