using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Khamsin.Generators;

internal sealed class RazorInput(string path, string text) : IEquatable<RazorInput>
{
    public string Path { get; } = path;

    public string Text { get; } = text;

    public bool Equals(RazorInput? other)
        => other != null && string.Equals(Path, other.Path, StringComparison.OrdinalIgnoreCase) && string.Equals(Text, other.Text, StringComparison.Ordinal);

    public override bool Equals(object? obj) => Equals(obj as RazorInput);

    public override int GetHashCode()
    {
        var hash = StringComparer.OrdinalIgnoreCase.GetHashCode(Path);
        return hash * 31 + Text.Length;
    }
}

internal sealed class KxManifest(
    string typeFullName,
    string accessibility,
    bool isComponent,
    bool canBeExtended,
    ImmutableArray<string> classes,
    bool isStrict = true)
    : IEquatable<KxManifest>
{
    public string TypeFullName { get; } = typeFullName;

    public string Accessibility { get; } = accessibility;

    public bool IsComponent { get; } = isComponent;

    /// <summary>True when every declaration of the type is partial, so a manifest part is legal.</summary>
    public bool CanBeExtended { get; } = canBeExtended;

    public ImmutableArray<string> Classes { get; } = classes;

    /// <summary>
    /// True for <c>KhamsinClass</c>-typed declarations, whose tokens are validated by the analyzer.
    /// Plain <c>string</c> members are best effort and filtered against the registry instead.
    /// </summary>
    public bool IsStrict { get; } = isStrict;

    public bool Equals(KxManifest? other)
    {
        if (other is null ||
            !string.Equals(TypeFullName, other.TypeFullName, StringComparison.Ordinal) ||
            !string.Equals(Accessibility, other.Accessibility, StringComparison.Ordinal) ||
            IsComponent != other.IsComponent ||
            CanBeExtended != other.CanBeExtended ||
            IsStrict != other.IsStrict ||
            Classes.Length != other.Classes.Length)
            return false;

        return !Classes.Where((t, i) => !string.Equals(t, other.Classes[i], StringComparison.Ordinal)).Any();
    }

    public override bool Equals(object? obj) => Equals(obj as KxManifest);

    public override int GetHashCode()
    {
        var hash = StringComparer.Ordinal.GetHashCode(TypeFullName);
        hash = hash * 31 + Classes.Length;
        return hash;
    }
}

internal sealed class ProjectSettings(string rootNamespace, string projectDirectory, string configFileName) : IEquatable<ProjectSettings>
{
    public string RootNamespace { get; } = rootNamespace;

    public string ProjectDirectory { get; } = projectDirectory;

    /// <summary>Configured configuration file name; empty when no <c>KhamsinConfig</c> property is set.</summary>
    public string ConfigFileName { get; } = configFileName;

    public bool Equals(ProjectSettings? other)
        => other is not null &&
           string.Equals(RootNamespace, other.RootNamespace, StringComparison.Ordinal) &&
           string.Equals(ProjectDirectory, other.ProjectDirectory, StringComparison.OrdinalIgnoreCase) &&
           string.Equals(ConfigFileName, other.ConfigFileName, StringComparison.OrdinalIgnoreCase);

    public override bool Equals(object? obj) => Equals(obj as ProjectSettings);

    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(RootNamespace);
}

/// <summary>The parsed configuration for one compilation, or the reason it is unusable.</summary>
internal sealed class ConfigInput
{
    internal static readonly ConfigInput None = new(null, [], string.Empty, string.Empty);

    private ConfigInput(KhamsinConfig? config, ImmutableArray<string> errors, string filePath, string json)
    {
        Config = config;
        Errors = errors;
        FilePath = filePath;
        Json = json;
    }

    internal static ConfigInput From(KhamsinConfig? config, ImmutableArray<string> errors, string filePath = "", string json = "")
        => config is null && errors.Length == 0 ? None : new ConfigInput(config, errors, filePath, json);

    /// <summary>Null when the file was missing or could not be parsed.</summary>
    internal KhamsinConfig? Config { get; }

    internal ImmutableArray<string> Errors { get; }

    internal string FilePath { get; }

    /// <summary>Raw configuration JSON, embedded in the assembly so consumers can merge it.</summary>
    internal string Json { get; }
}

/// <summary>A dynamic expression found inside a <c>[KhamsinClasses]</c> member.</summary>
internal sealed class KhamsinClassesDiagnostic(string text, Location location) : IEquatable<KhamsinClassesDiagnostic>
{
    public string Text { get; } = text;

    public Location Location { get; } = location;

    public bool Equals(KhamsinClassesDiagnostic? other)
    {
        if (other is null || !string.Equals(Text, other.Text, StringComparison.Ordinal))
            return false;

        return Location.SourceSpan.Equals(other.Location.SourceSpan) &&
               string.Equals(Location.SourceTree?.FilePath, other.Location.SourceTree?.FilePath, StringComparison.Ordinal);
    }

    public override bool Equals(object? obj) => Equals(obj as KhamsinClassesDiagnostic);

    public override int GetHashCode() => Text.GetHashCode() * 31 + Location.SourceSpan.Start;
}

/// <summary>Manifests and diagnostics produced by the <c>[KhamsinClasses]</c> attribute.</summary>
internal sealed class KhamsinClassesResult(
    ImmutableArray<KxManifest> manifests,
    ImmutableArray<KhamsinClassesDiagnostic> diagnostics)
    : IEquatable<KhamsinClassesResult>
{
    public static readonly KhamsinClassesResult Empty = new([], []);

    public ImmutableArray<KxManifest> Manifests { get; } = manifests;

    public ImmutableArray<KhamsinClassesDiagnostic> Diagnostics { get; } = diagnostics;

    public bool Equals(KhamsinClassesResult? other)
    {
        if (other is null || Manifests.Length != other.Manifests.Length || Diagnostics.Length != other.Diagnostics.Length)
            return false;

        for (var i = 0; i < Manifests.Length; i++)
            if (!Manifests[i].Equals(other.Manifests[i]))
                return false;

        for (var i = 0; i < Diagnostics.Length; i++)
            if (!Diagnostics[i].Equals(other.Diagnostics[i]))
                return false;

        return true;
    }

    public override bool Equals(object? obj) => Equals(obj as KhamsinClassesResult);

    public override int GetHashCode() => Manifests.Length * 31 + Diagnostics.Length;
}

internal sealed class GeneratorInputs(
    ImmutableArray<RazorInput> razorFiles,
    ImmutableArray<KxManifest> kxManifests,
    KhamsinClassesResult classes,
    ProjectSettings settings,
    Compilation compilation,
    ConfigInput config)
{
    public ImmutableArray<RazorInput> RazorFiles { get; } = razorFiles;

    public ImmutableArray<KxManifest> KxManifests { get; } = kxManifests;

    public KhamsinClassesResult Classes { get; } = classes;

    public ProjectSettings Settings { get; } = settings;

    public Compilation Compilation { get; } = compilation;

    public ConfigInput Config { get; } = config;
}
