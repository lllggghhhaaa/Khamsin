using Khamsin;

namespace Sample.App.Examples;

public enum Severity
{
    Info,
    Success,
    Warning,
    Error,
}

/// <summary>
/// Classes can live in plain C#. Members marked [KhamsinClasses] and the arguments of Kx and Cn are
/// extracted at build time and checked like markup: a typo fails the build with KHM002. A
/// KhamsinClass field without the attribute is still checked, but not extracted.
/// </summary>
[KhamsinManifest(Classes = "ring-4 ring-violet-300 bg-violet-50")]
public static class CSharpExamples
{
    /// <summary>A KhamsinClass field marked [KhamsinClasses]: the literal is extracted.</summary>
    [KhamsinClasses]
    public static readonly KhamsinClass Accent = "rounded-lg bg-violet-600 px-4 py-2 font-medium text-white shadow-md";

    /// <summary>A string constant works too, built from literals with +.</summary>
    [KhamsinClasses]
    public const string Outline = "rounded-lg border-2 border-dashed " + "border-violet-400 px-4 py-2 text-violet-700";

    /// <summary>Kx.When: both branches are extracted, the condition picks one at runtime.</summary>
    public static KhamsinClass Toggle(bool on) =>
        Kx.When(on, "border-green-500 bg-green-50 text-green-900", "border-line bg-muted text-fg-muted");

    /// <summary>Kx.Variant: every option is extracted; the key can be any type.</summary>
    public static KhamsinClass Status(Severity severity) => Kx.Variant(
        severity,
        (Severity.Info, "bg-sky-100 text-sky-800"),
        (Severity.Success, "bg-green-100 text-green-800"),
        (Severity.Warning, "bg-amber-100 text-amber-800"),
        (Severity.Error, "bg-red-100 text-red-800"));

    /// <summary>Cn.Of: strings, (condition, classes) and (condition, then, else) tuples, merged.</summary>
    public static KhamsinClass Button(bool primary, bool compact, bool disabled) => Cn.Of(
        "inline-flex items-center rounded-md border px-4 py-2 text-sm font-medium",
        (primary, "border-transparent bg-primary text-primary-foreground", "border-line bg-surface text-fg"),
        (compact, "px-2 py-1 text-xs"),
        (disabled, "pointer-events-none opacity-50"));
}

/// <summary>
/// Razor reads a bare @ in markup as code, so classes with an at-sign (container queries,
/// arbitrary at-rule variants) are written in C# and bound with class="@…".
/// </summary>
public static class AtClasses
{
    [KhamsinClasses]
    public static readonly KhamsinClass Container = "@container";
    [KhamsinClasses]
    public static readonly KhamsinClass NamedContainer = "@container/card";
    [KhamsinClasses]
    public static readonly KhamsinClass Cards = "grid grid-cols-1 gap-2 @sm:grid-cols-2 @xl:grid-cols-3";
    [KhamsinClasses]
    public static readonly KhamsinClass NamedRow = "flex flex-col gap-3 @md/card:flex-row @md/card:items-center";
    [KhamsinClasses]
    public static readonly KhamsinClass CustomSize = "text-sm text-fg-muted @content:text-base @content:text-fg";
    [KhamsinClasses]
    public static readonly KhamsinClass Arbitrary = "hidden @[28rem]:inline";
    [KhamsinClasses]
    public static readonly KhamsinClass MaxSize = "inline @max-md:hidden";

    [KhamsinClasses]

    public static readonly KhamsinClass HoverDevice = "hidden [@media(hover:hover)]:inline";
    [KhamsinClasses]
    public static readonly KhamsinClass TouchDevice = "inline [@media(hover:hover)]:hidden";
    [KhamsinClasses]
    public static readonly KhamsinClass Supports = "hidden [@supports(display:grid)]:inline";
}
