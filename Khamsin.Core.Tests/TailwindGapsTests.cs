namespace Khamsin.Core.Tests;

/// <summary>
/// Tailwind 4.1 features added after the coverage audit: container, justify-items/self, the
/// line-height and shadow-alpha modifiers, and the remaining structural, relational and negated
/// variants.
/// </summary>
public class TailwindGapsTests
{
    private static string Css(params string[] classes)
    {
        var parsed = new List<ParsedClass>();
        foreach (var token in classes)
        {
            Assert.True(KhamsinEngine.Default.TryParse(token, out var parsedClass, out var error), error?.Message);
            parsed.Add(parsedClass);
        }

        return CssEmitter.Emit(parsed, Theme.Default, includeTheme: false, includePreflight: false);
    }

    private static bool Known(string token) => KhamsinEngine.Default.TryParse(token, out _, out _);

    [Fact]
    public void Container_sets_full_width_and_steps_max_width_at_each_breakpoint()
    {
        var css = Css("container");

        Assert.Contains(".container{width:100%}", css);
        Assert.Contains("@media (min-width:40rem){.container{max-width:40rem}}", css);
        Assert.Contains("@media (min-width:96rem){.container{max-width:96rem}}", css);
        Assert.True(css.IndexOf("40rem", StringComparison.Ordinal) < css.IndexOf("96rem", StringComparison.Ordinal));
    }

    [Fact]
    public void A_later_max_width_utility_overrides_container()
    {
        var css = Css("max-w-sm", "container");

        Assert.True(
            css.LastIndexOf("max-width:96rem", StringComparison.Ordinal) < css.IndexOf(".max-w-sm", StringComparison.Ordinal),
            css);
    }

    [Theory]
    [InlineData("justify-items-center", "justify-items:center")]
    [InlineData("justify-items-normal", "justify-items:normal")]
    [InlineData("justify-self-end", "justify-self:end")]
    [InlineData("justify-self-auto", "justify-self:auto")]
    [InlineData("justify-normal", "justify-content:normal")]
    [InlineData("justify-baseline", "justify-content:baseline")]
    public void Justify_items_and_self_are_supported(string token, string declaration)
        => Assert.Contains(declaration, Css(token));

    [Theory]
    [InlineData("text-sm/6", "font-size:var(--text-sm);line-height:calc(var(--spacing) * 6)")]
    [InlineData("text-lg/loose", "font-size:var(--text-lg);line-height:2")]
    [InlineData("text-base/[1.7]", "font-size:var(--text-base);line-height:1.7")]
    [InlineData("text-[14px]/6", "font-size:14px;line-height:calc(var(--spacing) * 6)")]
    [InlineData("text-[14px]/[1.7]", "font-size:14px;line-height:1.7")]
    public void Text_size_takes_a_line_height_modifier(string token, string declarations)
        => Assert.Contains(declarations, Css(token));

    [Theory]
    [InlineData("text-sm/foo")]
    [InlineData("text-sm/")]
    [InlineData("shadow-lg/150")]
    [InlineData("shadow-lg/x")]
    [InlineData("p-4/6")]
    public void Invalid_modifiers_are_unknown(string token) => Assert.False(Known(token), token);

    [Fact]
    public void Shadow_alpha_modifier_rewrites_every_shadow_color()
    {
        var css = Css("shadow-lg/20");

        Assert.Contains(
            "box-shadow:0 10px 15px -3px oklab(from rgb(0 0 0 / 0.1) l a b / 20%),0 4px 6px -4px oklab(from rgb(0 0 0 / 0.1) l a b / 20%)",
            css);
        Assert.Contains("--khamsin-shadow-colored:0 10px 15px -3px var(--khamsin-shadow-color)", css);
    }

    [Theory]
    [InlineData("drop-shadow-lg/50", "var(--khamsin-drop-shadow-color,oklab(from rgb(0 0 0 / 0.15) l a b / 50%))")]
    [InlineData("text-shadow-lg/50", "var(--khamsin-text-shadow-color,oklab(from rgb(0 0 0 / 0.1) l a b / 50%))")]
    [InlineData("text-shadow-xs/[0.3]", "oklab(from rgb(0 0 0 / 0.2) l a b / 0.3)")]
    public void Drop_and_text_shadows_take_an_alpha_modifier(string token, string fragment)
        => Assert.Contains(fragment, Css(token));

    [Fact]
    public void Modified_classes_join_their_conflict_group()
    {
        Assert.Equal("text-sm/6", KhamsinMerger.Merge("text-lg", "text-sm/6"));
        Assert.Equal("shadow-md", KhamsinMerger.Merge("shadow-lg/20", "shadow-md"));
    }

    [Theory]
    [InlineData("only:flex", ".only\\:flex:only-child")]
    [InlineData("first-of-type:flex", ".first-of-type\\:flex:first-of-type")]
    [InlineData("last-of-type:flex", ".last-of-type\\:flex:last-of-type")]
    [InlineData("only-of-type:flex", ".only-of-type\\:flex:only-of-type")]
    [InlineData("nth-of-type-3:flex", ".nth-of-type-3\\:flex:nth-of-type(3)")]
    [InlineData("nth-last-of-type-[2n]:flex", ".nth-last-of-type-\\[2n\\]\\:flex:nth-last-of-type(2n)")]
    [InlineData("*:flex", ":is(.\\*\\:flex > *)")]
    [InlineData("**:flex", ":is(.\\*\\*\\:flex *)")]
    [InlineData("has-checked:flex", ".has-checked\\:flex:has(*:checked)")]
    [InlineData("group-has-checked:flex", ".group:has(*:checked) .group-has-checked\\:flex")]
    [InlineData("peer-has-checked:flex", ".peer:has(*:checked) ~ .peer-has-checked\\:flex")]
    [InlineData("not-has-checked:flex", ".not-has-checked\\:flex:not(:has(*:checked))")]
    [InlineData("in-focus:flex", ":where(*:focus) .in-focus\\:flex")]
    [InlineData("in-[.dark]:flex", ":where(.dark) .in-\\[\\.dark\\]\\:flex")]
    [InlineData("not-dark:flex", ".not-dark\\:flex:not(.dark *)")]
    public void Structural_and_relational_variants_build_their_selector(string token, string selector)
        => Assert.Contains(selector + "{", Css(token));

    [Theory]
    [InlineData("has-hover:flex", "@media (hover:hover)")]
    [InlineData("not-md:flex", "@media not all and (min-width:48rem)")]
    [InlineData("not-max-md:flex", "@media (min-width:48rem)")]
    [InlineData("not-print:flex", "@media not print")]
    [InlineData("pointer-none:flex", "@media (pointer: none)")]
    [InlineData("any-pointer-none:flex", "@media (any-pointer: none)")]
    [InlineData("supports-grid:flex", "@supports(grid:var(--tw))")]
    [InlineData("not-supports-grid:flex", "@supports not (grid:var(--tw))")]
    [InlineData("not-supports-[display:grid]:flex", "@supports not (display:grid)")]
    [InlineData("@[400px]:flex", "@container (min-width:400px)")]
    [InlineData("@min-md:flex", "@container (min-width:28rem)")]
    [InlineData("not-@md:flex", "@container not (min-width:28rem)")]
    public void Wrapper_variants_and_their_negations(string token, string wrapper)
        => Assert.Contains(wrapper + "{", Css(token));

    [Fact]
    public void Negated_media_dark_uses_the_media_query()
    {
        Assert.True(KhamsinConfig.TryParse("""{ "dark": "media" }""", out var config, out _));
        var theme = config!.ToTheme();
        Assert.True(VariantRegistry.Create(theme).TryGet("not-dark", out var variant));
        Assert.Equal("not all and (prefers-color-scheme: dark)", variant.Media);
    }

    [Theory]
    [InlineData("has-has-checked:flex")]
    [InlineData("in-in-focus:flex")]
    [InlineData("has-before:flex")]
    [InlineData("in-md:flex")]
    [InlineData("not-not-hover:flex")]
    [InlineData("supports-[a{b}]:flex")]
    public void Malformed_variants_are_unknown(string token) => Assert.False(Known(token), token);

    [Fact]
    public void Child_variants_sort_before_structural_states()
    {
        var css = Css("first:flex", "*:flex");

        Assert.True(css.IndexOf(":is(.\\*", StringComparison.Ordinal) < css.IndexOf(".first\\:flex", StringComparison.Ordinal), css);
    }

    [Theory]
    [InlineData("inline-table", "display:inline-table")]
    [InlineData("table-caption", "display:table-caption")]
    [InlineData("table-cell", "display:table-cell")]
    [InlineData("table-column", "display:table-column")]
    [InlineData("table-column-group", "display:table-column-group")]
    [InlineData("table-footer-group", "display:table-footer-group")]
    [InlineData("table-header-group", "display:table-header-group")]
    [InlineData("table-row-group", "display:table-row-group")]
    [InlineData("table-row", "display:table-row")]
    [InlineData("list-item", "display:list-item")]
    public void Table_display_values_are_supported(string token, string declaration)
        => Assert.Contains($"{{{declaration}}}", Css(token));

    [Fact]
    public void Table_display_values_conflict_with_other_display_utilities()
        => Assert.Equal("table-cell", KhamsinMerger.Merge("flex", "table-cell"));

    [Theory]
    [InlineData("border-spacing-2", "--khamsin-border-spacing-x:calc(var(--spacing) * 2);--khamsin-border-spacing-y:calc(var(--spacing) * 2);border-spacing:var(--khamsin-border-spacing-x,0) var(--khamsin-border-spacing-y,0)")]
    [InlineData("border-spacing-x-4", "--khamsin-border-spacing-x:calc(var(--spacing) * 4);border-spacing:var(--khamsin-border-spacing-x,0) var(--khamsin-border-spacing-y,0)")]
    [InlineData("border-spacing-y-px", "--khamsin-border-spacing-y:1px;")]
    [InlineData("border-spacing-[3px]", "--khamsin-border-spacing-x:3px;--khamsin-border-spacing-y:3px;")]
    public void Border_spacing_sets_both_axes_or_one(string token, string declarations)
        => Assert.Contains(declarations, Css(token));

    [Fact]
    public void Border_spacing_axes_merge_like_gap_axes()
    {
        Assert.Equal(KhamsinMerger.Merge("gap-x-2", "gap-4").Replace("gap", "border-spacing"), KhamsinMerger.Merge("border-spacing-x-2", "border-spacing-4"));
        Assert.Equal("border-spacing-x-2 border-spacing-y-4", KhamsinMerger.Merge("border-spacing-x-2", "border-spacing-y-4"));
    }

    [Theory]
    [InlineData("mask-add", "mask-composite:add")]
    [InlineData("mask-subtract", "mask-composite:subtract")]
    [InlineData("mask-intersect", "mask-composite:intersect")]
    [InlineData("mask-exclude", "mask-composite:exclude")]
    [InlineData("mask-alpha", "mask-mode:alpha")]
    [InlineData("mask-luminance", "mask-mode:luminance")]
    [InlineData("mask-match", "mask-mode:match-source")]
    [InlineData("mask-type-alpha", "mask-type:alpha")]
    [InlineData("mask-type-luminance", "mask-type:luminance")]
    [InlineData("mask-auto", "mask-size:auto")]
    [InlineData("mask-cover", "mask-size:cover")]
    [InlineData("mask-contain", "mask-size:contain")]
    [InlineData("mask-size-[10px_20px]", "mask-size:10px 20px")]
    [InlineData("mask-top-left", "mask-position:left top")]
    [InlineData("mask-top", "mask-position:top")]
    [InlineData("mask-center", "mask-position:center")]
    [InlineData("mask-bottom-right", "mask-position:right bottom")]
    [InlineData("mask-position-[center_top_1rem]", "mask-position:center top 1rem")]
    [InlineData("mask-repeat", "mask-repeat:repeat")]
    [InlineData("mask-no-repeat", "mask-repeat:no-repeat")]
    [InlineData("mask-repeat-x", "mask-repeat:repeat-x")]
    [InlineData("mask-repeat-space", "mask-repeat:space")]
    [InlineData("mask-repeat-round", "mask-repeat:round")]
    [InlineData("mask-origin-border", "mask-origin:border-box")]
    [InlineData("mask-origin-view", "mask-origin:view-box")]
    [InlineData("mask-no-clip", "mask-clip:no-clip")]
    public void Mask_properties_are_supported(string token, string declaration)
        => Assert.Contains($"{{{declaration}}}", Css(token));

    [Theory]
    [InlineData("mask-linear-50", "--khamsin-mask-linear-angle:50deg;")]
    [InlineData("-mask-linear-45", "--khamsin-mask-linear-angle:calc(45deg * -1);--khamsin-mask-linear:linear-gradient(")]
    [InlineData("mask-conic-7", "--khamsin-mask-conic-angle:7deg;")]
    [InlineData("-mask-conic-90", "--khamsin-mask-conic-angle:calc(90deg * -1);--khamsin-mask-conic:conic-gradient(")]
    public void Mask_gradient_angles_take_any_number(string token, string fragment)
        => Assert.Contains(fragment, Css(token));

    [Fact]
    public void Mask_shorthands_conflict_within_their_property()
    {
        Assert.Equal("mask-subtract", KhamsinMerger.Merge("mask-add", "mask-subtract"));
        Assert.Equal("mask-no-repeat", KhamsinMerger.Merge("mask-repeat-x", "mask-no-repeat"));
        Assert.Equal("mask-center mask-cover", KhamsinMerger.Merge("mask-center", "mask-cover"));
    }

    [Theory]
    [InlineData("rotate-50", "rotate:50deg")]
    [InlineData("rotate-7", "rotate:7deg")]
    [InlineData("rotate-45", "rotate:45deg")]
    [InlineData("-rotate-50", "rotate:calc(50deg * -1)")]
    [InlineData("rotate-[1turn]", "rotate:1turn")]
    [InlineData("rotate-none", "rotate:none")]
    public void Rotate_takes_any_whole_number(string token, string declaration)
        => Assert.Contains($"{{{declaration}}}", Css(token));

    [Theory]
    [InlineData("rotate-x-50", "--khamsin-rotate-x:rotateX(50deg);")]
    [InlineData("-rotate-y-7", "--khamsin-rotate-y:rotateY(calc(7deg * -1));")]
    [InlineData("rotate-z-200", "--khamsin-rotate-z:rotateZ(200deg);")]
    [InlineData("rotate-x-[45deg]", "--khamsin-rotate-x:rotateX(45deg);")]
    public void Rotate_axes_compose_into_transform(string token, string fragment)
    {
        var css = Css(token);
        Assert.Contains(fragment + Transform, css);
    }

    private const string Transform =
        "transform:var(--khamsin-rotate-x,) var(--khamsin-rotate-y,) var(--khamsin-rotate-z,) var(--khamsin-skew-x,) var(--khamsin-skew-y,)";

    [Theory]
    [InlineData("rotate-05")]
    [InlineData("rotate-1.5")]
    [InlineData("rotate-x")]
    public void Rotate_rejects_non_canonical_numbers(string token) => Assert.False(Known(token), token);

    [Theory]
    [InlineData("skew-3", "--khamsin-skew-x:skewX(3deg);--khamsin-skew-y:skewY(3deg);")]
    [InlineData("-skew-3", "--khamsin-skew-x:skewX(calc(3deg * -1));--khamsin-skew-y:skewY(calc(3deg * -1));")]
    [InlineData("skew-[3.5deg]", "--khamsin-skew-x:skewX(3.5deg);--khamsin-skew-y:skewY(3.5deg);")]
    [InlineData("skew-x-7", "--khamsin-skew-x:skewX(7deg);")]
    [InlineData("-skew-y-20", "--khamsin-skew-y:skewY(calc(20deg * -1));")]
    public void Skew_takes_any_whole_number_on_one_or_both_axes(string token, string fragment)
        => Assert.Contains(fragment + Transform, Css(token));

    [Fact]
    public void Skew_and_rotate_axes_combine_instead_of_overriding()
    {
        var css = Css("skew-x-3", "skew-y-6", "rotate-x-45");
        Assert.Contains("--khamsin-skew-x:skewX(3deg)", css);
        Assert.Contains("--khamsin-skew-y:skewY(6deg)", css);
        Assert.Contains("--khamsin-rotate-x:rotateX(45deg)", css);
        Assert.Equal("skew-x-3 skew-y-6 rotate-x-45", KhamsinMerger.Merge("skew-x-3 skew-y-6", "rotate-x-45"));
    }

    [Theory]
    [InlineData("hue-rotate-50", "--khamsin-hue-rotate:hue-rotate(50deg);filter:")]
    [InlineData("-hue-rotate-60", "--khamsin-hue-rotate:hue-rotate(calc(60deg * -1));filter:")]
    [InlineData("backdrop-hue-rotate-25", "--khamsin-backdrop-hue-rotate:hue-rotate(25deg);backdrop-filter:")]
    [InlineData("-backdrop-hue-rotate-90", "--khamsin-backdrop-hue-rotate:hue-rotate(calc(90deg * -1));backdrop-filter:")]
    public void Hue_rotate_takes_any_whole_number_and_negatives(string token, string fragment)
        => Assert.Contains(fragment, Css(token));

    [Fact]
    public void Bare_skew_overrides_a_single_axis()
        => Assert.Equal(
            KhamsinMerger.Merge("gap-x-2", "gap-4").Replace("gap-x-2", "skew-x-2").Replace("gap-4", "skew-4"),
            KhamsinMerger.Merge("skew-x-2", "skew-4"));

    [Theory]
    [InlineData("skew-1.5")]
    [InlineData("hue-rotate-05")]
    [InlineData("-skew-x")]
    public void Skew_and_hue_rotate_reject_non_canonical_numbers(string token) => Assert.False(Known(token), token);

    [Theory]
    [InlineData("-z-10", "z-index:-10")]
    [InlineData("-z-15", "z-index:-15")]
    [InlineData("-z-0", "z-index:0")]
    [InlineData("-z-[5]", "z-index:calc(5 * -1)")]
    [InlineData("-z-(--layer)", "z-index:calc(var(--layer) * -1)")]
    [InlineData("-order-2", "order:-2")]
    public void Z_index_and_order_take_negative_numbers(string token, string declaration)
        => Assert.Contains($"{{{declaration}}}", Css(token));

    [Theory]
    [InlineData("-z-auto")]
    [InlineData("-order-first")]
    [InlineData("-order-last")]
    [InlineData("-order-none")]
    public void Negative_keywords_are_unknown(string token) => Assert.False(Known(token), token);

    [Fact]
    public void Negative_z_index_conflicts_with_positive()
        => Assert.Equal("-z-10", KhamsinMerger.Merge("z-50", "-z-10"));

    [Theory]
    // Layout and flex/grid
    [InlineData("collapse", "visibility:collapse")]
    [InlineData("aspect-auto", "aspect-ratio:auto")]
    [InlineData("aspect-3/2", "aspect-ratio:3/2")]
    [InlineData("columns-3xs", "columns:var(--container-3xs)")]
    [InlineData("columns-15", "columns:15")]
    [InlineData("object-top-left", "object-position:left top")]
    [InlineData("box-decoration-clone", "-webkit-box-decoration-break:clone;box-decoration-break:clone")]
    [InlineData("flex-2", "flex:2")]
    [InlineData("flex-1/2", "flex:calc(1/2 * 100%)")]
    [InlineData("grow-3", "flex-grow:3")]
    [InlineData("shrink-2", "flex-shrink:2")]
    [InlineData("basis-xs", "flex-basis:var(--container-xs)")]
    [InlineData("grid-cols-none", "grid-template-columns:none")]
    [InlineData("grid-rows-none", "grid-template-rows:none")]
    [InlineData("col-2", "grid-column:2")]
    [InlineData("row-3", "grid-row:3")]
    [InlineData("col-[16_/_span_16]", "grid-column:16 / span 16")]
    [InlineData("col-span-15", "grid-column:span 15/span 15")]
    [InlineData("-col-start-1", "grid-column-start:-1")]
    [InlineData("-row-end-2", "grid-row-end:-2")]
    [InlineData("justify-center-safe", "justify-content:safe center")]
    [InlineData("items-end-safe", "align-items:safe flex-end")]
    [InlineData("items-baseline-last", "align-items:last baseline")]
    [InlineData("self-baseline-last", "align-self:last baseline")]
    [InlineData("content-normal", "align-content:normal")]
    [InlineData("place-self-end-safe", "place-self:safe end")]
    [InlineData("justify-items-center-safe", "justify-items:safe center")]
    // Sizing
    [InlineData("w-xs", "width:var(--container-xs)")]
    [InlineData("w-dvw", "width:100dvw")]
    [InlineData("min-w-xs", "min-width:var(--container-xs)")]
    [InlineData("max-w-prose", "max-width:65ch")]
    [InlineData("max-w-1/2", "max-width:50%")]
    [InlineData("h-lh", "height:1lh")]
    [InlineData("max-h-none", "max-height:none")]
    // Typography
    [InlineData("leading-3", "line-height:calc(var(--spacing) * 3)")]
    [InlineData("leading-tight", "line-height:1.25")]
    [InlineData("font-stretch-condensed", "font-stretch:condensed")]
    [InlineData("font-stretch-50%", "font-stretch:50%")]
    [InlineData("-tracking-wide", "letter-spacing:calc(0.025em * -1)")]
    [InlineData("-underline-offset-1", "text-underline-offset:calc(1px * -1)")]
    [InlineData("underline-offset-3", "text-underline-offset:3px")]
    [InlineData("align-sub", "vertical-align:sub")]
    [InlineData("wrap-anywhere", "overflow-wrap:anywhere")]
    [InlineData("text-inherit", "color:inherit")]
    [InlineData("bg-inherit", "background-color:inherit")]
    // Backgrounds and borders
    [InlineData("bg-top-left", "background-position:left top")]
    [InlineData("bg-position-[center_top_1rem]", "background-position:center top 1rem")]
    [InlineData("bg-size-[auto_100px]", "background-size:auto 100px")]
    [InlineData("bg-conic-180", "background-image:conic-gradient(from 180deg,var(--khamsin-gradient-stops,transparent))")]
    [InlineData("bg-linear-50", "background-image:linear-gradient(50deg,var(--khamsin-gradient-stops,transparent))")]
    [InlineData("bg-linear-to-r/oklch", "background-image:linear-gradient(to right in oklch,var(--khamsin-gradient-stops,transparent))")]
    [InlineData("bg-conic-90/longer", "background-image:conic-gradient(from 90deg in oklch longer hue,var(--khamsin-gradient-stops,transparent))")]
    [InlineData("rounded-ss-lg", "border-start-start-radius:var(--radius-lg)")]
    [InlineData("rounded-ee-md", "border-end-end-radius:var(--radius-md)")]
    [InlineData("border-hidden", "border-style:hidden")]
    [InlineData("-outline-offset-1", "outline-offset:calc(1px * -1)")]
    // Effects, filters, transforms
    [InlineData("mix-blend-plus-darker", "mix-blend-mode:plus-darker")]
    [InlineData("filter-none", "filter:none")]
    [InlineData("backdrop-filter-none", "backdrop-filter:none")]
    [InlineData("scale-none", "scale:none")]
    [InlineData("scale-3d", "scale:var(--khamsin-scale-x,1) var(--khamsin-scale-y,1) var(--khamsin-scale-z,1)")]
    [InlineData("translate-none", "translate:none")]
    [InlineData("transform-fill", "transform-box:fill-box")]
    [InlineData("perspective-origin-top-left", "perspective-origin:top left")]
    // Transitions, interactivity, SVG
    [InlineData("transition-discrete", "transition-behavior:allow-discrete")]
    [InlineData("duration-0", "--tw-duration:0ms;transition-duration:0ms")]
    [InlineData("duration-initial", "--tw-duration:initial;transition-duration:initial")]
    [InlineData("delay-50", "transition-delay:50ms")]
    [InlineData("ease-initial", "transition-timing-function:initial")]
    [InlineData("cursor-nwse-resize", "cursor:nwse-resize")]
    [InlineData("accent-auto", "accent-color:auto")]
    [InlineData("scheme-light-dark", "color-scheme:light dark")]
    [InlineData("resize", "resize:both")]
    [InlineData("snap-always", "scroll-snap-stop:always")]
    [InlineData("-scroll-ms-2", "scroll-margin-inline-start:calc(var(--spacing) * -2)")]
    [InlineData("stroke-none", "stroke:none")]
    public void Remaining_tailwind_utilities_are_supported(string token, string declarations)
        => Assert.Contains($"{{{declarations}}}", Css(token));

    [Theory]
    [InlineData("divide-dashed", ".divide-dashed>*+*{border-style:dashed}")]
    [InlineData("scale-50", "--khamsin-scale-x:50%;--khamsin-scale-y:50%;--khamsin-scale-z:50%;scale:var(--khamsin-scale-x) var(--khamsin-scale-y)")]
    [InlineData("-scale-x-100", "--khamsin-scale-x:calc(100% * -1);scale:var(--khamsin-scale-x) var(--khamsin-scale-y,1)")]
    [InlineData("scale-z-50", "--khamsin-scale-z:50%;scale:var(--khamsin-scale-x,1) var(--khamsin-scale-y,1) var(--khamsin-scale-z)")]
    [InlineData("translate-full", "--khamsin-translate-x:100%;--khamsin-translate-y:100%;translate:var(--khamsin-translate-x) var(--khamsin-translate-y)")]
    [InlineData("translate-[10px]", "--khamsin-translate-x:10px;--khamsin-translate-y:10px;")]
    [InlineData("translate-y-full", "--khamsin-translate-y:100%;")]
    [InlineData("grayscale-50", "--khamsin-grayscale:grayscale(50%);filter:")]
    [InlineData("invert-20", "--khamsin-invert:invert(20%);filter:")]
    [InlineData("sepia-50", "--khamsin-sepia:sepia(50%);filter:")]
    [InlineData("backdrop-opacity-50", "--khamsin-backdrop-opacity:opacity(50%);backdrop-filter:")]
    [InlineData("inset-ring", "--khamsin-ring-inset:inset;--khamsin-ring-width:1px;")]
    [InlineData("transform-gpu", "{transform:translateZ(0) var(--khamsin-rotate-x,)")]
    [InlineData("transform", "{" + Transform + "}")]
    public void Composed_utilities_set_their_variables(string token, string fragment)
        => Assert.Contains(fragment, Css(token));

    [Theory]
    [InlineData("text-inherit/50")]
    [InlineData("-underline-offset-auto")]
    [InlineData("-leading-3")]
    [InlineData("aspect-3/0")]
    [InlineData("aspect-03/2")]
    [InlineData("bg-linear-to-r/foo")]
    [InlineData("-tracking-[1px]x")]
    public void Malformed_new_utilities_are_unknown(string token) => Assert.False(Known(token), token);

    [Fact]
    public void Backdrop_opacity_joins_the_backdrop_filter_chain()
        => Assert.Contains("var(--khamsin-backdrop-invert,) var(--khamsin-backdrop-opacity,) var(--khamsin-backdrop-saturate,)", Css("backdrop-blur-sm"));

    [Theory]
    [InlineData("bg-red-500/(--o)", "background-color:color-mix(in oklab,var(--color-red-500) var(--o),transparent)")]
    [InlineData("text-blue-500/(--alpha)", "color:color-mix(in oklab,var(--color-blue-500) var(--alpha),transparent)")]
    [InlineData("bg-radial", "background-image:radial-gradient(circle,var(--khamsin-gradient-stops,transparent))")]
    [InlineData("bg-radial/oklch", "background-image:radial-gradient(circle in oklch,var(--khamsin-gradient-stops,transparent))")]
    [InlineData("bg-radial-[at_25%_25%]", "background-image:radial-gradient(at 25% 25%,var(--khamsin-gradient-stops,transparent))")]
    [InlineData("bg-conic", "background-image:conic-gradient(var(--khamsin-gradient-stops,transparent))")]
    [InlineData("bg-conic/longer", "background-image:conic-gradient(in oklch longer hue,var(--khamsin-gradient-stops,transparent))")]
    [InlineData("bg-[url('data:image/svg+xml;utf8,<svg/>')]", "background-image:url('data:image/svg+xml;utf8,<svg/>')")]
    [InlineData("[mask-image:url(data:image/png;base64,AAAA)]", "mask-image:url(data:image/png;base64,AAAA)")]
    public void Last_tailwind_gaps_are_supported(string token, string declarations)
        => Assert.Contains($"{{{declarations}}}", Css(token));

    [Theory]
    [InlineData("shadow/20", "box-shadow:0 1px 3px 0 oklab(from rgb(0 0 0 / 0.1) l a b / 20%)")]
    [InlineData("shadow-lg/(--o)", "box-shadow:0 10px 15px -3px oklab(from rgb(0 0 0 / 0.1) l a b / var(--o))")]
    public void Bare_and_variable_shadow_alpha(string token, string fragment)
        => Assert.Contains(fragment, Css(token));

    [Theory]
    [InlineData("not-group-hover:flex", ".not-group-hover\\:flex:not(.group:hover *){")]
    [InlineData("not-group-hover/card:flex", ".not-group-hover\\/card\\:flex:not(.group\\/card:hover *){")]
    [InlineData("not-peer-focus:flex", ".not-peer-focus\\:flex:not(.peer:focus ~ *){")]
    public void Negated_group_and_peer_states_drop_the_media_guard(string token, string rule)
    {
        var css = Css(token);
        Assert.Contains(rule, css);
        Assert.DoesNotContain("@media", css);
    }

    [Fact]
    public void Important_keeps_semicolons_inside_data_uris_intact()
        => Assert.Contains(
            "{background-image:url('data:image/svg+xml;utf8,<svg/>')!important}",
            Css("!bg-[url('data:image/svg+xml;utf8,<svg/>')]"));

    [Theory]
    [InlineData("bg-[a;b]")]
    [InlineData("bg-[x;url(a)]")]
    [InlineData("bg-[{]")]
    [InlineData("[color:red;background:blue]")]
    [InlineData("bg-[url(a)/*x*/]")]
    [InlineData("bg-red-500/(oops)")]
    [InlineData("-bg-radial")]
    [InlineData("bg-radial/foo")]
    public void Unsafe_or_malformed_values_stay_unknown(string token) => Assert.False(Known(token), token);

    [Theory]
    [InlineData("from-31%", "--khamsin-gradient-from-position:31%")]
    [InlineData("via-33%", "--khamsin-gradient-via-position:33%")]
    [InlineData("to-7%", "--khamsin-gradient-to-position:7%")]
    [InlineData("mask-b-from-31%", "--khamsin-mask-bottom-from:31%")]
    [InlineData("mask-x-to-83%", "--khamsin-mask-left-to:83%;--khamsin-mask-right-to:83%")]
    [InlineData("mask-radial-from-12%", "--khamsin-mask-radial-from:12%")]
    [InlineData("mask-t-from-4", "--khamsin-mask-top-from:calc(var(--spacing) * 4)")]
    [InlineData("mask-conic-to-12", "--khamsin-mask-conic-to:calc(var(--spacing) * 12)")]
    public void Stop_positions_take_any_whole_percentage_or_spacing_step(string token, string fragment)
        => Assert.Contains(fragment, Css(token));

    [Theory]
    [InlineData("from-031%")]
    [InlineData("from-%")]
    [InlineData("from-2.5%")]
    public void Malformed_stop_positions_stay_unknown(string token) => Assert.False(Known(token), token);

    [Theory]
    [InlineData("mask-t-from-50%", "--khamsin-mask-top:linear-gradient(to top,black var(--khamsin-mask-top-from,0%),transparent var(--khamsin-mask-top-to,100%))")]
    [InlineData("mask-b-from-50%", "--khamsin-mask-bottom:linear-gradient(to bottom,black var(--khamsin-mask-bottom-from,0%),transparent var(--khamsin-mask-bottom-to,100%))")]
    [InlineData("mask-radial-from-40%", ",black var(--khamsin-mask-radial-from,0%),transparent var(--khamsin-mask-radial-to,100%))")]
    [InlineData("mask-conic-from-60%", "conic-gradient(from var(--khamsin-mask-conic-angle,0deg),black var(--khamsin-mask-conic-from,0%)")]
    public void Masks_keep_the_inside_and_fade_toward_the_edge(string token, string fragment)
        => Assert.Contains(fragment, Css(token));

    [Theory]
    [InlineData("grid-cols-[17rem_minmax(0,1fr)]", "grid-template-columns:17rem minmax(0,1fr)")]
    [InlineData("grid-cols-[auto_repeat(2,1fr)_auto]", "grid-template-columns:auto repeat(2,1fr) auto")]
    public void Underscores_before_a_function_become_spaces(string token, string declaration)
        => Assert.Contains($"{{{declaration}}}", Css(token));

    [Theory]
    [InlineData("bg-red-500/[.35]", "color-mix(in oklab,var(--color-red-500) 35%,transparent)")]
    [InlineData("bg-red-500/[0.9]", "color-mix(in oklab,var(--color-red-500) 90%,transparent)")]
    [InlineData("bg-red-500/[35%]", "color-mix(in oklab,var(--color-red-500) 35%,transparent)")]
    public void Numeric_arbitrary_opacity_becomes_a_percentage(string token, string value)
        => Assert.Contains(value, Css(token));

    [Theory]
    [InlineData("marker:text-red-500", ":is(.marker\\:text-red-500 *, .marker\\:text-red-500)::marker{")]
    [InlineData("selection:bg-amber-300", ":is(.selection\\:bg-amber-300 *, .selection\\:bg-amber-300)::selection{")]
    public void Marker_and_selection_reach_descendants(string token, string selector)
        => Assert.Contains(selector, Css(token));
}
