namespace Khamsin;

/// <summary>
/// Loads the declarative built-in utility sheet (<c>Utilities/builtins.css</c>, embedded into the
/// assembly) and materializes it against a theme. The enter/exit animation family stays in code:
/// its values are formatted through the spacing scale and compose into the reserved
/// <c>khamsin-enter/exit</c> keyframes, which a text table cannot express.
/// </summary>
internal static class BuiltInTable
{
    private const string ResourceName = "Khamsin.builtins.css";

    private static readonly Lazy<IReadOnlyList<UtilityDefinition>> Definitions = new(ParseTable);

    internal static List<UtilityEntry> Create(Theme theme) => Create(theme, null);

    internal static List<UtilityEntry> Create(Theme theme, IReadOnlyList<UtilityDefinition>? customUtilities)
    {
        var parsed = Definitions.Value;
        var entries = new List<UtilityEntry>(parsed.Count + (customUtilities?.Count ?? 0) + 16);
        for (var i = 0; i < parsed.Count; i++)
            entries.Add(parsed[i].Materialize(theme, i + 1));

        // Custom utilities continue the file-position fallback after the built-in table.
        if (customUtilities is not null)
            for (var i = 0; i < customUtilities.Count; i++)
                entries.Add(customUtilities[i].Materialize(theme, parsed.Count + i + 1));

        // The enter/exit composition set: animate-in/out ride the duration variable the
        // duration-* utilities set, and the fade/zoom/slide families set the keyframe inputs.
        entries.AddRange(AnimationEntries());
        return entries;
    }

    private static IReadOnlyList<UtilityDefinition> ParseTable()
    {
        var assembly = typeof(BuiltInTable).Assembly;
        using var stream = assembly.GetManifestResourceStream(ResourceName);
        if (stream is null)
            throw new InvalidOperationException($"The embedded utility table '{ResourceName}' is missing from {assembly.FullName}.");

        using var reader = new StreamReader(stream);
        var text = reader.ReadToEnd();
        if (!UtilitySheet.TryParse(text, out var definitions, out var errors))
            throw new InvalidOperationException($"The embedded utility table '{ResourceName}' is invalid: {string.Join(" ", errors)}");

        return definitions;
    }

    private static readonly (string Key, string Value)[] ScaleSteps =
    [
        ("0", "0"),
        ("50", ".5"),
        ("75", ".75"),
        ("90", ".9"),
        ("95", ".95"),
        ("100", "1"),
        ("105", "1.05"),
        ("110", "1.1"),
        ("125", "1.25"),
        ("150", "1.5"),
        ("200", "2")
    ];

    /// <summary>animate-in/out plus the fade/zoom/slide families feeding the enter/exit keyframes.</summary>
    private static List<UtilityEntry> AnimationEntries()
    {
        var entries = new List<UtilityEntry>(14)
        {
            new UtilityEntry(
                "animate-in",
                UtilityKind.Enum,
                "animation",
                946,
                template: "animation:{v}",
                // The duration reads the --tw-duration variable the duration-* utilities set, so
                // `animate-in duration-300 ease-emphasized` composes like Tailwind's animate plugin.
                // Fill is backwards, not both: the enter keyframes include a transform, and a
                // forwards fill would leave an identity transform on the element after the
                // animation, turning it into a containing block that breaks position:fixed
                // descendants (popovers, dialogs) anchored inside animated containers.
                values: ToDictionary(("", "animation:khamsin-enter var(--tw-duration,0.15s) var(--ease-out) backwards")),
                arbitraryTemplate: "animation:{v}"),
            new UtilityEntry(
                "animate-out",
                UtilityKind.Enum,
                "animation",
                947,
                template: "animation:{v}",
                // Exits keep a forwards fill: the element is unmounted right after the animation,
                // and holding the end state (opacity 0) avoids a one-frame flash back to opacity 1.
                values: ToDictionary(("", "animation:khamsin-exit var(--tw-duration,0.15s) var(--ease-out) both")),
                arbitraryTemplate: "animation:{v}")
        };

        // fade-in-<opacity>, zoom-in-<percent> and slide-in-from-<edge>-<spacing> set the enter
        // variables consumed by the khamsin-enter keyframes; the -out family mirrors them.
        var fadeIn = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [string.Empty] = "--khamsin-enter-opacity:0",
            ["0"] = "--khamsin-enter-opacity:0",
        };
        var fadeOut = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [string.Empty] = "--khamsin-exit-opacity:0",
            ["0"] = "--khamsin-exit-opacity:0",
        };
        for (var opacity = 5; opacity <= 100; opacity += 5)
        {
            fadeIn[opacity.ToString()] = $"--khamsin-enter-opacity:{SpacingScale.FormatNumber(opacity / 100d)}";
            fadeOut[opacity.ToString()] = $"--khamsin-exit-opacity:{SpacingScale.FormatNumber(opacity / 100d)}";
        }

        entries.Add(new UtilityEntry("fade-in", UtilityKind.Enum, "enter/opacity", 948, template: "--khamsin-enter-opacity:{v}", values: fadeIn));
        entries.Add(new UtilityEntry("fade-out", UtilityKind.Enum, "exit/opacity", 949, template: "--khamsin-exit-opacity:{v}", values: fadeOut));

        foreach (var (prefix, group, template) in new[]
                 {
                     ("zoom-in", "enter/scale", "--khamsin-enter-scale:{v}"),
                     ("zoom-out", "exit/scale", "--khamsin-exit-scale:{v}"),
                 })
        {
            var zoomValues = new Dictionary<string, string>(StringComparer.Ordinal) { [string.Empty] = template.Replace("{v}", "0") };
            foreach (var step in ScaleSteps)
                zoomValues[step.Key] = template.Replace("{v}", step.Value);

            entries.Add(new UtilityEntry(prefix, UtilityKind.Enum, group, 950, template: template, values: zoomValues));
        }

        foreach (var edge in new[] { "top", "bottom", "left", "right" })
        {
            entries.Add(SlideEntry($"slide-in-from-{edge}",
                $"enter/translate-{(edge is "top" or "bottom" ? "y" : "x")}", edge, entering: true));
            entries.Add(SlideEntry($"slide-out-to-{edge}", $"exit/translate-{(edge is "top" or "bottom" ? "y" : "x")}", edge, entering: false));
        }

        return entries;
    }

    /// <summary>
    /// Slides enter from the named edge and exit toward it: top and left edges carry negative
    /// offsets, bottom and right positive ones.
    /// </summary>
    private static UtilityEntry SlideEntry(string prefix, string group, string edge, bool entering)
    {
        var axis = edge is "top" or "bottom" ? "y" : "x";
        var negative = edge is "top" or "left";
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var key in SpacingScale.Steps)
        {
            if (!SpacingScale.TryFormat(key, negative, out var formatted))
                continue;

            values[key] = $"--khamsin-{(entering ? "enter" : "exit")}-translate-{axis}:{formatted}";
        }

        return new UtilityEntry(
            prefix,
            UtilityKind.Enum,
            group,
            951,
            template: $"--khamsin-{(entering ? "enter" : "exit")}-translate-{axis}:{{v}}",
            values: values);
    }

    private static Dictionary<string, string> ToDictionary(params (string Value, string Declarations)[] values)
    {
        var dictionary = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var value in values) dictionary[value.Value] = value.Declarations;

        return dictionary;
    }
}
