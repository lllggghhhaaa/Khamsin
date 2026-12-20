namespace Sample.App.Examples;

/// <summary>
/// The build checks, with code that triggers each one. The samples are plain strings here: the
/// app compiles with warnings as errors, so writing them for real would stop the build.
/// </summary>
public static class DiagnosticCatalog
{
    public sealed record Rule(string Id, string Severity, string Title, string Trigger, string Fix);

    public static readonly IReadOnlyList<Rule> Rules =
    [
        new("KHM001", "Error", "Class value is not a literal",
            "<Badge Khamsin=\"@(isOn ? \"bg-red-500\" : \"bg-blue-500\")\" />   // fine: both literals\n" +
            "<Badge Khamsin=\"@(\"bg-\" + color)\" />                          // KHM001",
            "Pick between literals with Kx.When, Kx.Variant or Cn.Of, or pass a CSS variable:\n" +
            "Khamsin=\"@(\"bg-(--swatch)\")\" with style=\"--swatch: …\"."),
        new("KHM002", "Error", "Unknown class",
            """<Badge Khamsin="@("bg-blu-500 px-3")" />""",
            "Fix the name. The code fix removes the token."),
        new("KHM003", "Warning", "Conflicting classes in one literal",
            """<Badge Khamsin="@("p-2 p-4")" />   // p-2 never applies""",
            "Remove one. Defaults and overrides in separate literals are fine: that is merging."),
        new("KHM004", "Info", "Component tag not resolved",
            """<MyCard />   // with no @using for its namespace""",
            "Add the @using so the component's classes are collected."),
        new("KHM005", "Error", "Invalid khamsin.json or utility file",
            """{ "colors": { "Brand Color": "red" } }   // names: lowercase, digits, dashes""",
            "The message gives the line and column."),
        new("KHM006", "Warning", "A referenced library's config is invalid",
            "A library's embedded khamsin.json fails validation; it is ignored.",
            "Fix it in the library."),
        new("KHM007", "Warning", "class=\"…\" token looks like a misspelled utility",
            """<div class="flex itmes-center bg-red-500">""",
            "Fix the typo. Tokens that do not look like utilities (my-card) are never reported."),
        new("KHM008", "Error", "[KhamsinClasses] member is not a compile-time value",
            """[KhamsinClasses] string Classes => GetClasses();""",
            "Use literals, constants, +, ?:, ?? or interpolation of constants."),
        new("KHM009", "Warning", "Custom utility shadows a built-in",
            """@utility text-* { … }   // text is a multi-family built-in""",
            "Rename it, or confirm the override is intended."),
        new("KHM010", "Warning", "File in \"css\" does not exist",
            """{ "css": ["theme/missing.css"] }""",
            "Fix or remove the entry."),
    ];
}
