namespace Sample.App.Examples;

/// <summary>
/// Code shown on the pages. It lives in a .cs file because the Razor scanner reads markup text:
/// a Khamsin="…" written inside a .razor page would be extracted and checked as real classes.
/// </summary>
public static class Snippets
{
    public const string Button = """
        // Sample.Lib/Components/PrimaryButton.razor.cs
        public partial class PrimaryButton : KhamsinComponentBase
        {
            [KhamsinClasses]
            private const string Defaults = "rounded-md bg-ocean-600 px-4 py-2 …";
        }

        // PrimaryButton.razor
        <button class="@(Defaults + Khamsin)">@ChildContent</button>

        // Any page
        <PrimaryButton Khamsin="@("bg-green-600 hover:bg-green-700")">Save</PrimaryButton>
        """;

    public const string ContainerLabel = "@container + @sm: @xl:";
    public const string Container = """class="@container"   class="grid grid-cols-1 @sm:grid-cols-2 @xl:grid-cols-3" """;
    public const string NamedContainer = """class="@container/card"   class="flex flex-col @md/card:flex-row" """;
    public const string ContainerSizes = """@content: (khamsin.json "containers")   @[28rem]:   @max-md:""";
    public const string HoverMediaLabel = "[@media(hover:hover)]:";

    public const string KxWhen = """
        Kx.When(on,
            "border-green-500 bg-green-50 text-green-900",
            "border-line bg-muted text-fg-muted")
        """;

    public const string KxVariant = """
        Kx.Variant(severity,
            (Severity.Info, "bg-sky-100 text-sky-800"),
            (Severity.Success, "bg-green-100 text-green-800"),
            …)
        """;

    public const string CnOf = """
        Cn.Of("rounded-md border px-4 py-2 text-sm",
            (primary, "bg-primary text-primary-foreground", "bg-surface text-fg"),
            (compact, "px-2 py-1 text-xs"),
            (disabled, "pointer-events-none opacity-50"))
        """;

    public const string Variable = """
        <div class="w-(--progress)" style="--progress: @(percent)%">
        """;

    public const string Parameter = """
        <Badge Khamsin="@("bg-violet-100 text-violet-800")" />
        """;

    public const string BadgeOverride = """<Badge Text="amber" Khamsin="@("bg-amber-100 text-amber-800")" />""";
    public const string BadgeSize = """<Badge Text="large" Khamsin="@("px-4 py-1 text-sm")" />""";

    public const string ButtonVariants = """
        <PrimaryButton>Default</PrimaryButton>
        <PrimaryButton Khamsin="@("bg-surface text-fg ring-1 ring-line hover:bg-muted")">Secondary</PrimaryButton>
        <PrimaryButton Khamsin="@("bg-red-600 hover:bg-red-700")">Delete</PrimaryButton>
        """;

    public const string ButtonConditional = """
        <PrimaryButton Khamsin="@Kx.When(isPublished,
            "bg-green-600 hover:bg-green-700",
            "bg-amber-600 hover:bg-amber-700")">
        """;

    public const string KhamsinAttribute = """Khamsin="@("…")" """;
    public const string DefaultsPlusKhamsin = """class="@(Defaults + Khamsin)" """;
}
