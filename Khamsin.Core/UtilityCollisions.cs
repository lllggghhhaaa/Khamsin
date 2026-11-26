using System.Collections.Generic;
using System.Linq;

namespace Khamsin;

/// <summary>
/// Detects stem collisions between custom utility definitions and the built-in table (or between
/// custom tables). Collisions are legal — custom classes arbitrate after the built-ins — but a stem
/// shared with a multi-family built-in resolves differently per suffix shape, so the tooling warns.
/// </summary>
public static class UtilityCollisions
{
    /// <summary>Returns one message per collided stem, in first-seen order.</summary>
    public static IReadOnlyList<string> Find(IReadOnlyList<UtilityDefinition>? custom)
    {
        if (custom is not { Count: > 0 })
            return [];

        // Built-in stems that serve more than one conflict group (e.g. text → font sizes and colors).
        var builtInGroups = new Dictionary<string, HashSet<string>>(System.StringComparer.Ordinal);
        foreach (var entry in UtilityRegistry.Default.Entries)
        {
            var stem = Stem(entry.Prefix);
            if (stem.Length == 0)
                continue;

            if (!builtInGroups.TryGetValue(stem, out var groups))
                builtInGroups[stem] = groups = [];
            groups.Add(entry.Group);
        }

        var customStems = new List<KeyValuePair<string, List<string>>>();
        var byStem = new Dictionary<string, List<string>>(System.StringComparer.Ordinal);
        foreach (var definition in custom)
        {
            var stem = Stem(definition.Prefix);
            if (stem.Length == 0)
                continue;

            if (!byStem.TryGetValue(stem, out var names))
            {
                byStem[stem] = names = [];
                customStems.Add(new(stem, names));
            }

            names.Add(DefinitionName(definition));
        }

        var messages = new List<string>();
        foreach (var pair in customStems)
        {
            if (pair.Value.Count > 1)
            {
                var names = string.Join(", ", pair.Value);
                messages.Add($"custom utilities {names} share the stem '{pair.Key}'; later definitions arbitrate after earlier ones — confirm the overlap is intended.");
                continue;
            }

            if (builtInGroups.TryGetValue(pair.Key, out var stemGroups) && stemGroups.Count > 1)
            {
                var families = string.Join(", ", stemGroups.OrderBy(static g => g, System.StringComparer.Ordinal).Select(static g => "'" + g + "'"));
                messages.Add($"'{pair.Key}-*' collides with the built-in families {families}; custom classes arbitrate after the built-ins — confirm the override is intended.");
            }
        }

        return messages;
    }

    /// <summary>The conflict-free stem of a prefix: signs and label markers stripped.</summary>
    private static string Stem(string prefix)
    {
        var stem = prefix.TrimStart('-');
        var slash = stem.IndexOf('/');
        return slash >= 0 ? stem.Substring(0, slash) : stem;
    }

    /// <summary>How the author wrote the utility: functional stems read as 'stem-*', statics as-is.</summary>
    private static string DefinitionName(UtilityDefinition definition)
        => definition.Kind == UtilityKind.Static
            ? "'" + definition.Prefix + "'"
            : "'" + definition.Prefix + "-*'";
}
