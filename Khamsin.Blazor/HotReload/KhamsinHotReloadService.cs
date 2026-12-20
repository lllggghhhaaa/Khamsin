using System.Reflection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Khamsin.HotReload;

/// <summary>
/// Watches the project's sources and configuration and keeps <see cref="KhamsinLiveStylesheet"/>
/// current. Razor and C# hot reload apply code without running the build, so the post-compile
/// task that writes <c>khamsin.css</c> never sees the new classes; this service closes that gap
/// for development only.
/// </summary>
public sealed class KhamsinHotReloadService : IHostedService, IDisposable
{
    private readonly ILogger<KhamsinHotReloadService> _logger;
    private readonly KhamsinHotReloadOptions _options;
    private readonly List<FileSystemWatcher> _watchers = [];
    private readonly Timer _debounce;
    private int _refreshing;
    private bool _pending;
    private bool _disposed;

    public KhamsinHotReloadService(
        IOptions<KhamsinHotReloadOptions> options,
        IWebHostEnvironment environment,
        ILogger<KhamsinHotReloadService> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(environment);

        _logger = logger;
        _options = options.Value;
        _debounce = new Timer(_ => RunRefresh());

        var projectDirectory = _options.ProjectDirectory ?? environment.ContentRootPath;
        IsEnabled = _options.Enabled ?? (environment.IsDevelopment() && IsProjectDirectory(projectDirectory));
        if (!IsEnabled)
            return;

        var directories = KhamsinLiveStylesheet.ResolveDirectories(
            projectDirectory, _options.WatchProjectReferences, _options.AdditionalDirectories);
        var configPath = string.IsNullOrEmpty(_options.ConfigPath) ? null : Path.GetFullPath(_options.ConfigPath, projectDirectory);

        Stylesheet = new KhamsinLiveStylesheet(
            directories,
            configPath,
            _options.ApplicationAssembly ?? Assembly.GetEntryAssembly(),
            _options.ContentExtensions,
            _options.Minify,
            logger);
    }

    /// <summary>False outside development, or when the content root is not a project directory.</summary>
    public bool IsEnabled { get; }

    public KhamsinHotReloadOptions Options => _options;

    internal KhamsinLiveStylesheet? Stylesheet { get; }

    /// <summary>The published stylesheet version; 0 until the first change.</summary>
    public int Version => Stylesheet?.Version ?? 0;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (Stylesheet is null)
            return Task.CompletedTask;

        foreach (var directory in Stylesheet.Directories)
            _watchers.Add(CreateWatcher(directory));

        if (Stylesheet.ConfigPath is { } config && Path.GetDirectoryName(config) is { } configDirectory &&
            !Stylesheet.Directories.Any(directory => configDirectory.StartsWith(directory, StringComparison.OrdinalIgnoreCase)) &&
            Directory.Exists(configDirectory))
            _watchers.Add(CreateWatcher(configDirectory));

        KhamsinMetadataUpdateHandler.Updated += OnCodeUpdated;

        // Reading manifests and the initial scan touch every source file; keep them off startup.
        _ = Task.Run(() =>
        {
            try
            {
                Stylesheet.Initialize();
                _logger.LogInformation("Khamsin hot reload is watching {Directories}.", string.Join(", ", Stylesheet.Directories));
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Khamsin hot reload failed to start.");
            }
        }, cancellationToken);

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        KhamsinMetadataUpdateHandler.Updated -= OnCodeUpdated;
        foreach (var watcher in _watchers)
            watcher.EnableRaisingEvents = false;

        return Task.CompletedTask;
    }

    /// <summary>Waits until the stylesheet version differs from <paramref name="knownVersion"/>.</summary>
    public Task WaitForChangeAsync(int knownVersion, CancellationToken cancellationToken)
        => Stylesheet?.WaitForChangeAsync(knownVersion, cancellationToken) ?? Task.Delay(Timeout.Infinite, cancellationToken);

    /// <summary>The live stylesheet text.</summary>
    public string GetCss() => Stylesheet?.GetCss() ?? string.Empty;

    /// <summary>Schedules a refresh after the debounce period; bursts of events collapse into one.</summary>
    public void ScheduleRefresh()
    {
        if (Stylesheet is null || _disposed)
            return;

        try
        {
            _debounce.Change(_options.Debounce, Timeout.InfiniteTimeSpan);
        }
        catch (ObjectDisposedException)
        {
        }
    }

    public void Dispose()
    {
        _disposed = true;
        KhamsinMetadataUpdateHandler.Updated -= OnCodeUpdated;
        _debounce.Dispose();
        foreach (var watcher in _watchers)
            watcher.Dispose();

        _watchers.Clear();
    }

    private void OnCodeUpdated() => ScheduleRefresh();

    private FileSystemWatcher CreateWatcher(string directory)
    {
        var watcher = new FileSystemWatcher(directory)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
            InternalBufferSize = 64 * 1024,
        };

        watcher.Changed += OnFileEvent;
        watcher.Created += OnFileEvent;
        watcher.Deleted += OnFileEvent;
        watcher.Renamed += OnFileEvent;
        watcher.Error += (_, args) =>
        {
            // Overflow drops events; a full refresh compares timestamps, so nothing is lost.
            _logger.LogDebug(args.GetException(), "Khamsin hot reload watcher error; refreshing.");
            ScheduleRefresh();
        };
        watcher.EnableRaisingEvents = true;
        return watcher;
    }

    private void OnFileEvent(object sender, FileSystemEventArgs args)
    {
        if (KhamsinLiveStylesheet.IsExcluded(args.FullPath))
            return;

        ScheduleRefresh();
    }

    private void RunRefresh()
    {
        if (Stylesheet is null)
            return;

        // One refresh at a time; events during a refresh run one more afterwards.
        if (Interlocked.Exchange(ref _refreshing, 1) == 1)
        {
            Volatile.Write(ref _pending, true);
            return;
        }

        try
        {
            do
            {
                Volatile.Write(ref _pending, false);
                if (Stylesheet.Refresh())
                    _logger.LogInformation("Khamsin hot reload: stylesheet updated (version {Version}).", Stylesheet.Version);
            }
            while (Volatile.Read(ref _pending));
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Khamsin hot reload failed to regenerate the stylesheet.");
        }
        finally
        {
            Volatile.Write(ref _refreshing, 0);
        }
    }

    private static bool IsProjectDirectory(string directory)
    {
        try
        {
            return Directory.Exists(directory) && Directory.EnumerateFiles(directory, "*.csproj").Any();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
