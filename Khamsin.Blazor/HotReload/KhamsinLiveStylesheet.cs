using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Khamsin.Extraction;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Khamsin.HotReload;

/// <summary>
/// The development stylesheet. It starts from every class manifest compiled into the app and its
/// Khamsin libraries, adds every utility-shaped token found in the watched sources, and is
/// regenerated whenever a source or the configuration changes. It is a superset of the build
/// stylesheet (no tree shaking) so that an edit never needs a rebuild to get its CSS.
/// </summary>
internal sealed partial class KhamsinLiveStylesheet
{
    private static readonly HashSet<string> ExcludedDirectories =
        new(StringComparer.OrdinalIgnoreCase) { "bin", "obj", "node_modules", ".git", ".vs", ".idea", ".vscode" };

    private readonly object _gate = new();
    private readonly IReadOnlyList<string> _directories;
    private readonly string? _configPath;
    private readonly Assembly? _application;
    private readonly ISet<string> _extensions;
    private readonly bool _minify;
    private readonly ILogger _logger;
    private readonly Dictionary<string, SourceFile> _files = new(StringComparer.OrdinalIgnoreCase);

    private HashSet<string>? _manifestClasses;
    private List<ConfigSource>? _libraryConfigs;
    private KhamsinEngine _engine = KhamsinEngine.Default;
    private string _customCss = string.Empty;
    private string? _configFingerprint;
    private string? _css;
    private int _version;
    private TaskCompletionSource _changed = NewSignal();

    public KhamsinLiveStylesheet(
        IReadOnlyList<string> directories,
        string? configPath,
        Assembly? application,
        ISet<string> extensions,
        bool minify,
        ILogger? logger = null)
    {
        _directories = directories;
        _configPath = configPath;
        _application = application;
        _extensions = extensions;
        _minify = minify;
        _logger = logger ?? NullLogger.Instance;
    }

    /// <summary>0 until the first change: the browser keeps the build stylesheet until then.</summary>
    public int Version
    {
        get { lock (_gate) return _version; }
    }

    public IReadOnlyList<string> Directories => _directories;

    public string? ConfigPath => _configPath;

    /// <summary>Reads the manifests, configuration and sources without publishing a version.</summary>
    public void Initialize()
    {
        lock (_gate)
        {
            LoadConfigurationIfChanged();
            ScanSources();
        }
    }

    /// <summary>
    /// Picks up changed sources and configuration. Returns true and bumps <see cref="Version"/> when
    /// the stylesheet changed. Only files whose timestamp or size moved are read again.
    /// </summary>
    public bool Refresh()
    {
        KhamsinEngine? reconfigured = null;
        bool published;

        lock (_gate)
        {
            var configChanged = LoadConfigurationIfChanged();
            if (configChanged) reconfigured = _engine;

            var sourcesChanged = ScanSources();
            // Until something changes the browser keeps the build stylesheet, which is current.
            if (!configChanged && !sourcesChanged)
                return false;

            published = Publish(Generate());
        }

        // Runtime merges must classify custom tokens the way the new stylesheet does.
        if (reconfigured is not null)
            KhamsinMerger.Reconfigure(reconfigured);

        return published;
    }

    /// <summary>The current live stylesheet, generated on first request.</summary>
    public string GetCss()
    {
        lock (_gate)
        {
            if (_css is not null)
                return _css;

            LoadConfigurationIfChanged();
            ScanSources();
            return _css = Generate();
        }
    }

    /// <summary>Completes when <see cref="Version"/> differs from <paramref name="knownVersion"/>.</summary>
    public Task WaitForChangeAsync(int knownVersion, CancellationToken cancellationToken)
    {
        Task signal;
        lock (_gate)
        {
            if (_version != knownVersion)
                return Task.CompletedTask;

            signal = _changed.Task;
        }

        return signal.WaitAsync(cancellationToken);
    }

    /// <summary>Distinct classes currently in the stylesheet's input, for diagnostics and tests.</summary>
    internal IReadOnlyCollection<string> Classes
    {
        get
        {
            lock (_gate) return CollectClasses();
        }
    }

    private bool Publish(string css)
    {
        if (string.Equals(css, _css, StringComparison.Ordinal))
            return false;

        _css = css;
        _version++;
        var previous = _changed;
        _changed = NewSignal();
        previous.TrySetResult();
        return true;
    }

    private string Generate()
    {
        var classes = CollectClasses();
        var started = Environment.TickCount64;
        var css = _engine.Generate(classes, _minify, _customCss).Css;
        _logger.LogDebug("Khamsin hot reload: {Count} classes -> {Bytes} bytes in {Elapsed} ms.",
            classes.Count, css.Length, Environment.TickCount64 - started);

        return css;
    }

    private HashSet<string> CollectClasses()
    {
        _manifestClasses ??= ReadManifestClasses();
        var classes = new HashSet<string>(_manifestClasses, StringComparer.Ordinal);
        foreach (var file in _files.Values)
            classes.UnionWith(file.Classes);

        return classes;
    }

    /// <summary>Rescans sources whose timestamp or size changed; returns true when any did.</summary>
    private bool ScanSources()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var changed = false;

        foreach (var directory in _directories)
        {
            foreach (var path in EnumerateSources(directory))
            {
                if (!seen.Add(path))
                    continue;

                FileInfo info;
                try
                {
                    info = new FileInfo(path);
                    if (!info.Exists)
                        continue;
                }
                catch (IOException)
                {
                    continue;
                }

                var stamp = info.LastWriteTimeUtc.Ticks;
                if (_files.TryGetValue(path, out var existing) && existing.Stamp == stamp && existing.Length == info.Length)
                    continue;

                if (!TryRead(path, out var text))
                    continue;

                var classes = ClassCandidateScanner.Scan(text, _engine);
                if (existing is null || !existing.Classes.SetEquals(classes))
                    changed = true;

                _files[path] = new SourceFile(stamp, info.Length, classes);
            }
        }

        foreach (var path in _files.Keys.Where(path => !seen.Contains(path)).ToList())
        {
            _files.Remove(path);
            changed = true;
        }

        return changed;
    }

    private IEnumerable<string> EnumerateSources(string root)
    {
        if (!Directory.Exists(root))
            yield break;

        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var directory = pending.Pop();
            string[] files;
            string[] children;
            try
            {
                files = Directory.GetFiles(directory);
                children = Directory.GetDirectories(directory);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            foreach (var file in files)
                if (_extensions.Contains(Path.GetExtension(file)))
                    yield return file;

            foreach (var child in children)
                if (!ExcludedDirectories.Contains(Path.GetFileName(child)))
                    pending.Push(child);
        }
    }

    /// <summary>True when a path is inside a directory the scan never enters.</summary>
    internal static bool IsExcluded(string path)
    {
        foreach (var segment in path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
            if (ExcludedDirectories.Contains(segment))
                return true;

        return false;
    }

    /// <summary>
    /// Reloads the engine when the configuration file or any file it lists changed. An invalid
    /// edit (often a half-typed JSON document) keeps the previous engine and logs why.
    /// </summary>
    private bool LoadConfigurationIfChanged()
    {
        _libraryConfigs ??= ReadLibraryConfigs();

        var fingerprint = ConfigFingerprint(out var config, out var errors);
        if (string.Equals(fingerprint, _configFingerprint, StringComparison.Ordinal))
            return false;

        var first = _configFingerprint is null;
        _configFingerprint = fingerprint;

        if (errors.Count > 0)
        {
            foreach (var error in errors)
                _logger.LogWarning("Khamsin hot reload: {Error} The previous configuration stays in effect.", error);

            return false;
        }

        if (!TryCreateEngine(config, out var engine, out var customCss))
            return false;

        _engine = engine;
        _customCss = customCss;

        // Token validity depends on the theme and custom utilities.
        _files.Clear();
        if (!first)
            _logger.LogInformation("Khamsin hot reload: configuration reloaded from {Path}.", _configPath);

        return !first;
    }

    private string ConfigFingerprint(out KhamsinConfig? config, out List<string> errors)
    {
        config = null;
        errors = [];
        if (string.IsNullOrEmpty(_configPath) || !File.Exists(_configPath))
            return "none";

        var builder = new StringBuilder();
        if (!TryRead(_configPath, out var json))
            return _configFingerprint ?? "unreadable";

        builder.Append(json.GetHashCode(StringComparison.Ordinal)).Append('|');
        if (!KhamsinConfig.TryParse(json, out config, out var parseErrors) || config is null)
        {
            errors.AddRange(parseErrors.Select(error => $"{_configPath}: {error}"));
            config = null;
            return builder.ToString();
        }

        var directory = Path.GetDirectoryName(_configPath) ?? string.Empty;
        foreach (var path in (config.CssFiles ?? []).Concat(config.UtilityFiles ?? []))
        {
            if (string.IsNullOrWhiteSpace(path))
                continue;

            var full = Path.GetFullPath(path, directory);
            var info = new FileInfo(full);
            builder.Append(full).Append(':').Append(info.Exists ? info.LastWriteTimeUtc.Ticks : -1).Append('|');
        }

        return builder.ToString();
    }

    /// <summary>Mirrors the build task: library configurations by assembly name, the app's last.</summary>
    private bool TryCreateEngine(KhamsinConfig? appConfig, out KhamsinEngine engine, out string customCss)
    {
        engine = KhamsinEngine.Default;
        var configurations = new List<KhamsinConfig>();
        var css = new StringBuilder();

        foreach (var library in _libraryConfigs!)
        {
            if (!KhamsinConfig.TryParse(library.Json, out var parsed, out _) || parsed is null)
                continue;

            if (library.Utilities.Length > 0)
                parsed.Utilities = [library.Utilities];

            configurations.Add(parsed);
            if (!string.IsNullOrWhiteSpace(library.Css))
                css.AppendLine(library.Css);
        }

        if (appConfig is not null)
        {
            var directory = Path.GetDirectoryName(_configPath) ?? string.Empty;
            var utilities = new List<string>();
            foreach (var path in appConfig.UtilityFiles ?? [])
            {
                if (TryRead(Path.GetFullPath(path, directory), out var text))
                    utilities.Add(text);
                else
                    _logger.LogWarning("Khamsin hot reload: utility file '{Path}' was not found.", path);
            }

            appConfig.Utilities = utilities;
            configurations.Add(appConfig);

            foreach (var path in appConfig.CssFiles ?? [])
                if (!string.IsNullOrWhiteSpace(path) && TryRead(Path.GetFullPath(path, directory), out var text))
                    css.AppendLine(text);
        }
        else if (_application is not null)
        {
            foreach (var own in ReadConfigs(_application))
                if (KhamsinConfig.TryParse(own.Json, out var parsed, out _) && parsed is not null)
                {
                    if (own.Utilities.Length > 0) parsed.Utilities = [own.Utilities];
                    configurations.Add(parsed);
                    if (!string.IsNullOrWhiteSpace(own.Css)) css.AppendLine(own.Css);
                }
        }

        customCss = css.ToString();
        if (configurations.Count == 0)
            return true;

        var merged = KhamsinConfig.Merge(configurations);
        if (merged.Utilities is not { Count: > 0 })
        {
            engine = new KhamsinEngine(merged.ToTheme());
            return true;
        }

        if (!KhamsinEngine.TryParseUtilities(merged.Utilities, out var definitions, out var errors))
        {
            foreach (var error in errors)
                _logger.LogWarning("Khamsin hot reload: custom utilities: {Error} The previous configuration stays in effect.", error);

            return false;
        }

        engine = new KhamsinEngine(merged.ToTheme(), definitions);
        return true;
    }

    private List<ConfigSource> ReadLibraryConfigs()
        => KhamsinAssemblies()
            .Where(assembly => assembly != _application)
            .OrderBy(assembly => assembly.GetName().Name, StringComparer.Ordinal)
            .SelectMany(ReadConfigs)
            .ToList();

    private static IEnumerable<ConfigSource> ReadConfigs(Assembly assembly)
    {
        IList<CustomAttributeData> attributes;
        try
        {
            attributes = assembly.GetCustomAttributesData();
        }
        catch (Exception exception) when (exception is FileNotFoundException or TypeLoadException or BadImageFormatException)
        {
            yield break;
        }

        foreach (var attribute in attributes)
        {
            if (attribute.AttributeType.FullName != "Khamsin.KhamsinConfigAttribute")
                continue;

            yield return new ConfigSource(
                NamedString(attribute, "Json"),
                NamedString(attribute, "Css"),
                NamedString(attribute, "Utilities"));
        }
    }

    /// <summary>
    /// Every class manifest in the app and the Khamsin libraries it references. Hot reload cannot
    /// see which library components the edited code renders, so it keeps them all.
    /// </summary>
    private HashSet<string> ReadManifestClasses()
    {
        var classes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var assembly in KhamsinAssemblies())
        {
            AddManifests(classes, SafeAttributes(assembly.GetCustomAttributesData));

            Type?[] types;
            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException exception)
            {
                types = exception.Types;
            }

            foreach (var type in types)
                if (type is not null)
                    AddManifests(classes, SafeAttributes(type.GetCustomAttributesData));
        }

        return classes;
    }

    private static IList<CustomAttributeData> SafeAttributes(Func<IList<CustomAttributeData>> read)
    {
        try
        {
            return read();
        }
        catch (Exception exception) when (exception is FileNotFoundException or TypeLoadException or BadImageFormatException)
        {
            return [];
        }
    }

    private static void AddManifests(HashSet<string> classes, IList<CustomAttributeData> attributes)
    {
        foreach (var attribute in attributes)
            if (attribute.AttributeType.FullName == "Khamsin.KhamsinManifestAttribute")
                foreach (var token in KhamsinEngine.Tokenize(NamedString(attribute, "Classes")))
                    classes.Add(token);
    }

    /// <summary>The application and, transitively, the referenced assemblies built against Khamsin.</summary>
    private List<Assembly> KhamsinAssemblies()
    {
        var result = new List<Assembly>();
        if (_application is null)
            return result;

        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pending = new Queue<Assembly>();
        pending.Enqueue(_application);
        visited.Add(_application.GetName().Name ?? string.Empty);

        while (pending.Count > 0)
        {
            var assembly = pending.Dequeue();
            result.Add(assembly);

            foreach (var reference in assembly.GetReferencedAssemblies())
            {
                var name = reference.Name ?? string.Empty;
                if (!visited.Add(name) || IsFrameworkName(name) || name.StartsWith("Khamsin.", StringComparison.Ordinal))
                    continue;

                Assembly loaded;
                try
                {
                    loaded = Assembly.Load(reference);
                }
                catch (Exception exception) when (exception is FileNotFoundException or FileLoadException or BadImageFormatException)
                {
                    continue;
                }

                if (loaded.GetReferencedAssemblies().Any(static r => r.Name == "Khamsin.Core"))
                    pending.Enqueue(loaded);
            }
        }

        return result;
    }

    private static bool IsFrameworkName(string name)
        => name is "mscorlib" or "netstandard" ||
           name.StartsWith("System", StringComparison.Ordinal) ||
           name.StartsWith("Microsoft.", StringComparison.Ordinal);

    private static string NamedString(CustomAttributeData attribute, string name)
    {
        foreach (var argument in attribute.NamedArguments)
            if (argument.MemberName == name && argument.TypedValue.Value is string value)
                return value;

        return string.Empty;
    }

    private static bool TryRead(string path, out string text)
    {
        // Editors replace files while saving; a short retry rides out the sharing violation.
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                text = File.ReadAllText(path);
                return true;
            }
            catch (FileNotFoundException)
            {
                break;
            }
            catch (DirectoryNotFoundException)
            {
                break;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException && attempt < 3)
            {
                Thread.Sleep(25);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                break;
            }
        }

        text = string.Empty;
        return false;
    }

    /// <summary>
    /// The directories to watch: the project, referenced projects that contain components, and any
    /// extra directories. Nested directories are dropped because the walk is recursive.
    /// </summary>
    internal static IReadOnlyList<string> ResolveDirectories(string projectDirectory, bool includeReferences, IEnumerable<string> additional)
    {
        var candidates = new List<string> { Path.GetFullPath(projectDirectory) };

        if (includeReferences)
            candidates.AddRange(ComponentProjectReferences(projectDirectory));

        candidates.AddRange(additional.Select(path => Path.GetFullPath(path, projectDirectory)));

        var result = new List<string>();
        foreach (var candidate in candidates.Select(Path.TrimEndingDirectorySeparator).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(path => path.Length))
            if (Directory.Exists(candidate) && !result.Any(parent => IsUnder(candidate, parent)))
                result.Add(candidate);

        return result;
    }

    private static IEnumerable<string> ComponentProjectReferences(string projectDirectory)
    {
        string[] projects;
        try
        {
            projects = Directory.GetFiles(projectDirectory, "*.csproj");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            yield break;
        }

        foreach (var project in projects)
        {
            if (!TryRead(project, out var text))
                continue;

            foreach (Match match in ProjectReferencePattern().Matches(text))
            {
                var include = match.Groups[1].Value.Replace('\\', Path.DirectorySeparatorChar);
                var directory = Path.GetDirectoryName(Path.GetFullPath(include, projectDirectory));
                if (directory is not null && ContainsComponents(directory))
                    yield return directory;
            }
        }
    }

    private static bool ContainsComponents(string directory)
    {
        try
        {
            return Directory.Exists(directory) &&
                   Directory.EnumerateFiles(directory, "*.razor", SearchOption.AllDirectories).Any(path => !IsExcluded(path));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool IsUnder(string path, string parent)
        => path.StartsWith(parent + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    [GeneratedRegex(@"<ProjectReference\s+Include\s*=\s*""([^""]+)""", RegexOptions.IgnoreCase)]
    private static partial Regex ProjectReferencePattern();

    private sealed record SourceFile(long Stamp, long Length, HashSet<string> Classes);

    private sealed record ConfigSource(string Json, string Css, string Utilities);
}
