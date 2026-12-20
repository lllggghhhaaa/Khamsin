using System.Text;
using Khamsin.HotReload;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Khamsin.Blazor.Tests;

/// <summary>Development hot reload: source scanning, regeneration and the change stream.</summary>
[Collection(nameof(MergerStateCollection))]
public sealed class HotReloadTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("khamsin-hot-").FullName;
    private readonly KhamsinEngine? _previousEngine = KhamsinMerger.ConfiguredEngine;

    public void Dispose()
    {
        KhamsinMerger.ConfiguredEngine = _previousEngine;
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private string Write(string relativePath, string content)
    {
        var path = Path.Combine(_root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);

        // Guarantee a distinct timestamp even on coarse file systems.
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(Interlocked.Increment(ref _tick)));
        return path;
    }

    private static int _tick;

    private KhamsinLiveStylesheet Create(string? config = "khamsin.json")
        => new(
            [_root],
            config is null ? null : Path.Combine(_root, config),
            application: null,
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".razor", ".cs" },
            minify: true,
            NullLogger.Instance);

    [Fact]
    public void Version_stays_zero_until_a_source_changes()
    {
        Write("Pages/Home.razor", """<div class="p-4">Home</div>""");
        var live = Create();
        live.Initialize();

        Assert.Equal(0, live.Version);
        Assert.False(live.Refresh());
        Assert.Equal(0, live.Version);
    }

    [Fact]
    public void Editing_a_component_adds_its_new_classes()
    {
        Write("Pages/Home.razor", """<div class="p-4">Home</div>""");
        var live = Create();
        live.Initialize();

        Write("Pages/Home.razor", """<div class="p-4 bg-rose-500 md:flex">Home</div>""");

        Assert.True(live.Refresh());
        Assert.Equal(1, live.Version);
        var css = live.GetCss();
        Assert.Contains(".bg-rose-500{", css, StringComparison.Ordinal);
        Assert.Contains(".md\\:flex{", css, StringComparison.Ordinal);
    }

    [Fact]
    public void Unchanged_sources_do_not_publish_a_new_version()
    {
        Write("Pages/Home.razor", """<div class="p-4">Home</div>""");
        var live = Create();
        live.Initialize();
        Write("Pages/Home.razor", """<div class="p-4 grid">Home</div>""");
        Assert.True(live.Refresh());

        Assert.False(live.Refresh());
        Assert.Equal(1, live.Version);
    }

    [Fact]
    public void New_and_code_behind_files_are_picked_up()
    {
        var live = Create();
        live.Initialize();

        Write("Components/Badge.razor.cs", """partial class Badge { [KhamsinClasses] const string D = "rounded-full text-xs"; }""");

        Assert.True(live.Refresh());
        Assert.Contains("rounded-full", live.Classes);
        Assert.Contains(".text-xs{", live.GetCss(), StringComparison.Ordinal);
    }

    [Fact]
    public void Build_output_directories_are_ignored()
    {
        Write("obj/Debug/Generated.razor", """<div class="bg-lime-300"></div>""");
        var live = Create();
        live.Initialize();

        Assert.DoesNotContain("bg-lime-300", live.Classes);
        Assert.True(KhamsinLiveStylesheet.IsExcluded(Path.Combine(_root, "bin", "x.cs")));
    }

    [Fact]
    public void Config_edits_reload_the_theme_and_the_merger()
    {
        Write("khamsin.json", """{ "colors": { "brand": "#112233" } }""");
        Write("Pages/Home.razor", """<div class="bg-brand">Home</div>""");
        var live = Create();
        live.Initialize();
        Assert.Contains("bg-brand", live.Classes);

        Write("khamsin.json", """{ "colors": { "brand": "#112233", "accent": "#445566" } }""");
        Write("Pages/Home.razor", """<div class="bg-brand text-accent">Home</div>""");

        Assert.True(live.Refresh());
        Assert.Contains(".text-accent{", live.GetCss(), StringComparison.Ordinal);
        Assert.Contains("text-accent", live.Classes);
        Assert.Equal("text-accent", KhamsinMerger.Merge("text-white", "text-accent"));
    }

    [Fact]
    public void Invalid_config_keeps_the_previous_theme()
    {
        Write("khamsin.json", """{ "colors": { "brand": "#112233" } }""");
        Write("Pages/Home.razor", """<div class="bg-brand">Home</div>""");
        var live = Create();
        live.Initialize();

        Write("khamsin.json", """{ "colors": { "brand": """);
        live.Refresh();

        Assert.Contains("bg-brand", live.Classes);
    }

    [Fact]
    public void Config_css_files_are_bundled_and_watched()
    {
        Write("theme/tokens.css", ":root{--canvas:white}");
        Write("khamsin.json", """{ "css": ["theme/tokens.css"] }""");
        var live = Create();
        live.Initialize();
        Assert.Contains("--canvas:white", live.GetCss(), StringComparison.Ordinal);

        Write("theme/tokens.css", ":root{--canvas:black}");

        Assert.True(live.Refresh());
        Assert.Contains("--canvas:black", live.GetCss(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Waiters_complete_when_a_version_is_published()
    {
        Write("Pages/Home.razor", """<div class="p-4">Home</div>""");
        var live = Create();
        live.Initialize();

        var waiter = live.WaitForChangeAsync(0, CancellationToken.None);
        Assert.False(waiter.IsCompleted);

        Write("Pages/Home.razor", """<div class="p-4 italic">Home</div>""");
        live.Refresh();

        await waiter.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(live.WaitForChangeAsync(0, CancellationToken.None).IsCompleted);
    }

    [Fact]
    public void Referenced_component_projects_are_watched()
    {
        Write("App/App.csproj", """
            <Project Sdk="Microsoft.NET.Sdk.Web">
              <ItemGroup>
                <ProjectReference Include="..\Lib\Lib.csproj" />
                <ProjectReference Include="../Engine/Engine.csproj" />
              </ItemGroup>
            </Project>
            """);
        Write("Lib/Lib.csproj", "<Project />");
        Write("Lib/Button.razor", "<button />");
        Write("Engine/Engine.csproj", "<Project />");
        Write("Engine/Code.cs", "class C {}");

        var directories = KhamsinLiveStylesheet.ResolveDirectories(Path.Combine(_root, "App"), includeReferences: true, []);

        Assert.Equal([Path.Combine(_root, "App"), Path.Combine(_root, "Lib")], directories);
    }

    [Fact]
    public async Task Event_stream_sends_the_current_and_next_versions()
    {
        Write("App.csproj", "<Project />");
        Write("Pages/Home.razor", """<div class="p-4">Home</div>""");
        using var service = new KhamsinHotReloadService(
            Options.Create(new KhamsinHotReloadOptions { ProjectDirectory = _root, Enabled = true, Debounce = TimeSpan.Zero }),
            new TestEnvironment(_root),
            NullLogger<KhamsinHotReloadService>.Instance);
        service.Stylesheet!.Initialize();

        var body = new MemoryStream();
        var context = new DefaultHttpContext { Response = { Body = body } };
        using var aborted = new CancellationTokenSource();
        context.RequestAborted = aborted.Token;

        var stream = KhamsinHotReloadExtensions.StreamAsync(context, service);

        Write("Pages/Home.razor", """<div class="p-4 underline">Home</div>""");
        Assert.True(service.Stylesheet.Refresh());

        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!Encoding.UTF8.GetString(body.ToArray()).Contains("data: 1", StringComparison.Ordinal) && DateTime.UtcNow < deadline)
            await Task.Delay(10);

        await aborted.CancelAsync();
        await stream.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal("text/event-stream", context.Response.ContentType);
        Assert.Contains("data: 1\n\n", Encoding.UTF8.GetString(body.ToArray()), StringComparison.Ordinal);
    }

    [Fact]
    public void Disabled_outside_development_by_default()
    {
        Write("App.csproj", "<Project />");
        using var service = new KhamsinHotReloadService(
            Options.Create(new KhamsinHotReloadOptions { ProjectDirectory = _root }),
            new TestEnvironment(_root, "Production"),
            NullLogger<KhamsinHotReloadService>.Instance);

        Assert.False(service.IsEnabled);
        Assert.Equal(string.Empty, service.GetCss());
    }

    [Fact]
    public void Script_lists_the_configured_stylesheets()
    {
        var script = KhamsinHotReloadScript.Build(["khamsin.css", "khamsin-endpoint.css"]);

        Assert.Contains("""const names = ["khamsin.css","khamsin-endpoint.css"];""", script, StringComparison.Ordinal);
        Assert.DoesNotContain("__NAMES__", script, StringComparison.Ordinal);
    }

    private sealed class TestEnvironment(string root, string name = "Development") : IWebHostEnvironment
    {
        public string WebRootPath { get; set; } = Path.Combine(root, "wwwroot");
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string ApplicationName { get; set; } = "Test";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        public string ContentRootPath { get; set; } = root;
        public string EnvironmentName { get; set; } = name;
    }
}

[CollectionDefinition(nameof(MergerStateCollection), DisableParallelization = true)]
public sealed class MergerStateCollection;
