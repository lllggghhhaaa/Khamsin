namespace Sample.App.Examples;

/// <summary>The sidebar: every page of the sample, grouped the way the docs are.</summary>
public static class Navigation
{
    public sealed record Page(string Title, string Href, string Summary);

    public sealed record Group(string Title, IReadOnlyList<Page> Pages);

    public static readonly IReadOnlyList<Group> Groups =
    [
        new("Start",
        [
            new("Overview", "", "What Khamsin is and how the sample is organized."),
            new("Class syntax", "syntax", "Variants, modifiers, negatives, arbitrary values and CSS variables."),
        ]),
        new("Utilities",
        [
            new("Layout and sizing", "layout", "Display, position, flex, grid, alignment, spacing and sizing."),
            new("Typography", "typography", "Fonts, sizes, leading, tracking, decoration, wrapping and lists."),
            new("Color and backgrounds", "color", "The palette, opacity, semantic tokens and gradients."),
            new("Borders and rings", "borders", "Widths, styles, radii, dividers, outlines and rings."),
            new("Effects and filters", "effects", "Shadows, opacity, blending, filters and masks."),
            new("Transforms and motion", "motion", "Translate, scale, rotate, skew, transitions and animations."),
            new("Interactivity", "interactivity", "Cursors, scrolling, forms, tables and SVG."),
        ]),
        new("Variants",
        [
            new("States and selectors", "variants", "Pseudo-classes, structure, group, peer, has, not and arbitrary selectors."),
            new("Responsive and media", "responsive", "Breakpoints, container queries, dark mode and media features."),
        ]),
        new("Customize",
        [
            new("Theme and config", "theme", "Every khamsin.json key, custom CSS and custom utilities."),
        ]),
        new("C#",
        [
            new("C# API", "csharp", "KhamsinClass, merging, Kx, Cn and the class attributes, live."),
            new("Components", "components", "Component defaults, overrides and library tree shaking."),
        ]),
        new("Build",
        [
            new("Diagnostics", "diagnostics", "The KHM001-KHM010 build checks and how to fix each one."),
            new("Pipeline checks", "pipeline", "Live checks against the generated stylesheet and its delivery."),
        ]),
    ];
}
