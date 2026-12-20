using System.Reflection;

namespace Khamsin.HotReload;

/// <summary>Settings for development hot reload of the generated stylesheet.</summary>
public sealed class KhamsinHotReloadOptions
{
    /// <summary>
    /// Turns hot reload on or off. When unset it is on in the Development environment and only
    /// when the content root holds a project file, so a published app never watches anything.
    /// </summary>
    public bool? Enabled { get; set; }

    /// <summary>The project to watch. Defaults to the content root, which is the project under <c>dotnet run</c> and <c>dotnet watch</c>.</summary>
    public string? ProjectDirectory { get; set; }

    /// <summary>
    /// Also watches referenced projects that contain <c>.razor</c> files, read from the project
    /// file's <c>ProjectReference</c> items, so editing a component library updates the app.
    /// </summary>
    public bool WatchProjectReferences { get; set; } = true;

    /// <summary>More directories to scan and watch, absolute or relative to <see cref="ProjectDirectory"/>.</summary>
    public IList<string> AdditionalDirectories { get; } = [];

    /// <summary>Configuration file, relative to <see cref="ProjectDirectory"/>. Matches the <c>KhamsinConfig</c> MSBuild property.</summary>
    public string ConfigPath { get; set; } = "khamsin.json";

    /// <summary>Extensions scanned for classes.</summary>
    public ISet<string> ContentExtensions { get; } =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".razor", ".cshtml", ".cs", ".html", ".htm" };

    /// <summary>Route prefix of the hot reload endpoints.</summary>
    public string PathBase { get; set; } = "/_khamsin";

    /// <summary>
    /// File names of the stylesheet links the browser script updates in place. Add the route of
    /// <c>MapKhamsinCss</c> when the page links that instead of the static asset.
    /// </summary>
    public IList<string> StylesheetNames { get; } = ["khamsin.css"];

    /// <summary>Quiet period after the last file event before regenerating; editors save in bursts.</summary>
    public TimeSpan Debounce { get; set; } = TimeSpan.FromMilliseconds(80);

    /// <summary>The live stylesheet is readable by default.</summary>
    public bool Minify { get; set; }

    /// <summary>The application assembly whose manifests and configuration seed the stylesheet. Defaults to the entry assembly.</summary>
    public Assembly? ApplicationAssembly { get; set; }
}
