namespace Khamsin;

/// <summary>
/// The canonical composition tails. Composed utilities set their own variable(s) and declare
/// <c>--khamsin-composes</c>; the materializer appends the matching tail so every utility of a
/// family carries the same composed declaration without repeating it in the table.
/// </summary>
internal static class UtilityCompositions
{
    internal static readonly Dictionary<string, string> Tails = new(StringComparer.Ordinal)
    {
        ["filter"] =
            "filter:var(--khamsin-blur,) var(--khamsin-brightness,) var(--khamsin-contrast,) var(--khamsin-grayscale,) var(--khamsin-hue-rotate,) var(--khamsin-invert,) var(--khamsin-saturate,) var(--khamsin-sepia,) var(--khamsin-drop-shadow,)",
        ["backdrop"] =
            "backdrop-filter:var(--khamsin-backdrop-blur,) var(--khamsin-backdrop-brightness,) var(--khamsin-backdrop-contrast,) var(--khamsin-backdrop-grayscale,) var(--khamsin-backdrop-hue-rotate,) var(--khamsin-backdrop-invert,) var(--khamsin-backdrop-saturate,) var(--khamsin-backdrop-sepia,)",
        ["numeric"] =
            "font-variant-numeric:var(--khamsin-numeric,) var(--khamsin-ordinal,) var(--khamsin-slashed-zero,) var(--khamsin-fraction,)",
        ["mask-top"] =
            "--khamsin-mask-top:linear-gradient(to bottom,transparent var(--khamsin-mask-top-from,0%),black var(--khamsin-mask-top-to,100%));mask-image:var(--khamsin-mask-top,) var(--khamsin-mask-right,) var(--khamsin-mask-bottom,) var(--khamsin-mask-left,) var(--khamsin-mask-radial,) var(--khamsin-mask-linear,) var(--khamsin-mask-conic,);mask-composite:intersect;",
        ["mask-right"] =
            "--khamsin-mask-right:linear-gradient(to left,transparent var(--khamsin-mask-right-from,0%),black var(--khamsin-mask-right-to,100%));mask-image:var(--khamsin-mask-top,) var(--khamsin-mask-right,) var(--khamsin-mask-bottom,) var(--khamsin-mask-left,) var(--khamsin-mask-radial,) var(--khamsin-mask-linear,) var(--khamsin-mask-conic,);mask-composite:intersect;",
        ["mask-bottom"] =
            "--khamsin-mask-bottom:linear-gradient(to top,transparent var(--khamsin-mask-bottom-from,0%),black var(--khamsin-mask-bottom-to,100%));mask-image:var(--khamsin-mask-top,) var(--khamsin-mask-right,) var(--khamsin-mask-bottom,) var(--khamsin-mask-left,) var(--khamsin-mask-radial,) var(--khamsin-mask-linear,) var(--khamsin-mask-conic,);mask-composite:intersect;",
        ["mask-left"] =
            "--khamsin-mask-left:linear-gradient(to right,transparent var(--khamsin-mask-left-from,0%),black var(--khamsin-mask-left-to,100%));mask-image:var(--khamsin-mask-top,) var(--khamsin-mask-right,) var(--khamsin-mask-bottom,) var(--khamsin-mask-left,) var(--khamsin-mask-radial,) var(--khamsin-mask-linear,) var(--khamsin-mask-conic,);mask-composite:intersect;",
        ["mask-x"] =
            "--khamsin-mask-left:linear-gradient(to right,transparent var(--khamsin-mask-left-from,0%),black var(--khamsin-mask-left-to,100%));--khamsin-mask-right:linear-gradient(to left,transparent var(--khamsin-mask-right-from,0%),black var(--khamsin-mask-right-to,100%));mask-image:var(--khamsin-mask-top,) var(--khamsin-mask-right,) var(--khamsin-mask-bottom,) var(--khamsin-mask-left,) var(--khamsin-mask-radial,) var(--khamsin-mask-linear,) var(--khamsin-mask-conic,);mask-composite:intersect;",
        ["mask-y"] =
            "--khamsin-mask-top:linear-gradient(to bottom,transparent var(--khamsin-mask-top-from,0%),black var(--khamsin-mask-top-to,100%));--khamsin-mask-bottom:linear-gradient(to top,transparent var(--khamsin-mask-bottom-from,0%),black var(--khamsin-mask-bottom-to,100%));mask-image:var(--khamsin-mask-top,) var(--khamsin-mask-right,) var(--khamsin-mask-bottom,) var(--khamsin-mask-left,) var(--khamsin-mask-radial,) var(--khamsin-mask-linear,) var(--khamsin-mask-conic,);mask-composite:intersect;",
        ["mask-radial"] =
            "--khamsin-mask-radial:radial-gradient(var(--khamsin-mask-radial-shape,circle) var(--khamsin-mask-radial-size,closest-side) at var(--khamsin-mask-radial-position,center),transparent var(--khamsin-mask-radial-from,0%),black var(--khamsin-mask-radial-to,100%));mask-image:var(--khamsin-mask-top,) var(--khamsin-mask-right,) var(--khamsin-mask-bottom,) var(--khamsin-mask-left,) var(--khamsin-mask-radial,) var(--khamsin-mask-linear,) var(--khamsin-mask-conic,);mask-composite:intersect;",
        ["mask-linear"] =
            "--khamsin-mask-linear:linear-gradient(var(--khamsin-mask-linear-angle,0deg),transparent var(--khamsin-mask-linear-from,0%),black var(--khamsin-mask-linear-to,100%));mask-image:var(--khamsin-mask-top,) var(--khamsin-mask-right,) var(--khamsin-mask-bottom,) var(--khamsin-mask-left,) var(--khamsin-mask-radial,) var(--khamsin-mask-linear,) var(--khamsin-mask-conic,);mask-composite:intersect;",
        ["mask-conic"] =
            "--khamsin-mask-conic:conic-gradient(var(--khamsin-mask-conic-angle,0deg),transparent var(--khamsin-mask-conic-from,0%),black var(--khamsin-mask-conic-to,100%));mask-image:var(--khamsin-mask-top,) var(--khamsin-mask-right,) var(--khamsin-mask-bottom,) var(--khamsin-mask-left,) var(--khamsin-mask-radial,) var(--khamsin-mask-linear,) var(--khamsin-mask-conic,);mask-composite:intersect;",
        ["ring"] =
            "box-shadow:var(--khamsin-ring-inset,) 0 0 0 var(--khamsin-ring-offset-width,0px) var(--khamsin-ring-offset-color,#fff), var(--khamsin-ring-inset,) 0 0 0 var(--khamsin-ring-width) var(--khamsin-ring-color,currentColor)",
        ["translate-x"] =
            "translate:var(--khamsin-translate-x) var(--khamsin-translate-y,0) var(--khamsin-translate-z,0)",
        ["translate-y"] =
            "translate:var(--khamsin-translate-x,0) var(--khamsin-translate-y) var(--khamsin-translate-z,0)",
        ["translate-z"] =
            "translate:var(--khamsin-translate-x,0) var(--khamsin-translate-y,0) var(--khamsin-translate-z)",
        ["scale"] =
            "scale:var(--khamsin-scale-x) var(--khamsin-scale-y)",
        ["scale-x"] =
            "scale:var(--khamsin-scale-x) var(--khamsin-scale-y,1)",
        ["scale-y"] =
            "scale:var(--khamsin-scale-x,1) var(--khamsin-scale-y)",
    };

    /// <summary>Appends the named composition tails to a declaration string.</summary>
    internal static string Apply(string declarations, IReadOnlyList<string> names)
    {
        var builder = new System.Text.StringBuilder(declarations);
        foreach (var name in names)
        {
            if (!Tails.TryGetValue(name, out var tail))
                continue;

            if (builder.Length > 0)
                builder.Append(';');

            builder.Append(tail);
        }

        return builder.ToString();
    }
}
