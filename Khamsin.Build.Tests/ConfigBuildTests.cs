using Xunit;

namespace Khamsin.Build.Tests;

/// <summary>
/// End-to-end coverage for khamsin.json: the props/targets wiring, the task's ConfigPath
/// parameter, the incremental input (config edits regenerate exactly once) and the analyzer's
/// config-aware validation during a real SDK build.
/// </summary>
public class ConfigBuildTests
{
    [Fact]
    public void Config_tokens_reach_the_generated_stylesheet()
    {
        using var fixture = new BuildFixture(homeMarkup: """
            @page "/"

            <h1 class="text-3xl tracking-wide bg-primary dark:bg-primary">Home</h1>
            """);
        fixture.SetConfig("""
            {
              "dark": ".theme-dark",
              "colors": { "primary": "#0a7d33" },
              "fonts": { "display": "Georgia, serif" }
            }
            """);

        var result = fixture.Build();
        Assert.True(result.ExitCode == 0, result.AllOutput);
        var css = fixture.Css;

        Assert.Contains("--color-primary:#0a7d33", css);
        Assert.Contains(".bg-primary", css);
        Assert.Contains("background-color:var(--color-primary)", css);
        Assert.Contains("--font-display:Georgia, serif", css);
        Assert.Contains(".theme-dark .dark\\:bg-primary{", css);
        Assert.DoesNotContain(".dark .dark\\:bg-primary{", css);
    }

    [Fact]
    public void Config_colors_pass_analyzer_validation()
    {
        using var fixture = new BuildFixture(homeMarkup: """
            @page "/"

            <h1 class="text-3xl tracking-wide bg-primary">Home</h1>
            """);
        fixture.SetConfig("""{ "colors": { "primary": "#0a7d33" } }""");

        var result = fixture.Build();
        Assert.True(result.ExitCode == 0, result.AllOutput);
        Assert.DoesNotContain("KHM002", result.AllOutput);
        Assert.Contains(".bg-primary{", fixture.Css);
    }

    [Fact]
    public void Config_edit_regenerates_the_stylesheet()
    {
        using var fixture = new BuildFixture();
        fixture.SetConfig("""{ "colors": { "primary": "#0a7d33" } }""");
        Assert.Equal(0, fixture.Build().ExitCode);
        Assert.Contains("#0a7d33", fixture.Css);

        fixture.SetConfig("""{ "colors": { "primary": "#1240ab" } }""");
        var rebuild = fixture.Build();
        Assert.Equal(0, rebuild.ExitCode);
        Assert.Contains("#1240ab", fixture.Css);
        Assert.DoesNotContain("#0a7d33", fixture.Css);
    }

    [Fact]
    public void Editing_a_config_css_file_regenerates_the_stylesheet()
    {
        using var fixture = new BuildFixture();
        fixture.SetConfig("""{ "css": ["wwwroot/theme.css"] }""");
        WriteAppCss(fixture, ".brand-before{color:red}");

        Assert.Equal(0, fixture.Build().ExitCode);
        Assert.Contains(".brand-before{color:red}", fixture.Css, StringComparison.Ordinal);

        WriteAppCss(fixture, ".brand-after{color:blue}");
        var rebuild = fixture.Build("normal");

        Assert.Equal(0, rebuild.ExitCode);
        Assert.Contains(".brand-after{color:blue}", fixture.Css, StringComparison.Ordinal);
        Assert.DoesNotContain(".brand-before", fixture.Css, StringComparison.Ordinal);
        Assert.DoesNotContain("Skipping target \"KhamsinGenerateCss\"", rebuild.AllOutput, StringComparison.Ordinal);
    }

    [Fact]
    public void Deleting_a_config_css_file_regenerates_the_stylesheet()
    {
        using var fixture = new BuildFixture();
        fixture.SetConfig("""{ "css": ["wwwroot/theme.css"] }""");
        WriteAppCss(fixture, ".brand-removed{color:red}");

        Assert.Equal(0, fixture.Build().ExitCode);
        Assert.Contains(".brand-removed{color:red}", fixture.Css, StringComparison.Ordinal);

        File.Delete(Path.Combine(fixture.Root, "App", "wwwroot", "theme.css"));
        var rebuild = fixture.Build("normal");

        Assert.Equal(0, rebuild.ExitCode);
        Assert.Contains("KHM010", rebuild.AllOutput, StringComparison.Ordinal);
        Assert.DoesNotContain(".brand-removed", fixture.Css, StringComparison.Ordinal);
        Assert.DoesNotContain("Skipping target \"KhamsinGenerateCss\"", rebuild.AllOutput, StringComparison.Ordinal);
    }

    [Fact]
    public void Library_css_from_wwwroot_reaches_the_app_stylesheet()
    {
        using var fixture = new BuildFixture(homeMarkup: """
            @page "/"

            <Card>Body</Card>
            """);
        fixture.SetLibraryConfig("""{ "css": ["wwwroot/card.css"] }""");

        var directory = Path.Combine(fixture.Root, "Lib", "wwwroot");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "card.css"), ".card-bundled{color:green}");

        var result = fixture.Build();
        Assert.True(result.ExitCode == 0, result.AllOutput);
        Assert.Contains(".card-bundled{color:green}", fixture.Css, StringComparison.Ordinal);
    }

    private static void WriteAppCss(BuildFixture fixture, string css)
    {
        var directory = Path.Combine(fixture.Root, "App", "wwwroot");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "theme.css"), css);
    }

    [Fact]
    public void Invalid_config_fails_the_build_with_errors()
    {
        using var fixture = new BuildFixture();
        fixture.SetConfig("""{ "colors": { "primary": "red; bad" } }""");

        var result = fixture.Build();
        Assert.NotEqual(0, result.ExitCode);
        Assert.Contains("KHM", result.AllOutput);
    }

    [Fact]
    public void Library_config_reaches_the_app_stylesheet()
    {
        using var fixture = new BuildFixture(homeMarkup: """
            @page "/"

            <Card Khamsin="@("bg-brand")">Body</Card>
            """);
        fixture.SetLibraryConfig("""{ "colors": { "brand": "#123456" } }""");

        var result = fixture.Build();
        Assert.True(result.ExitCode == 0, result.AllOutput);
        Assert.DoesNotContain("KHM002", result.AllOutput);
        Assert.Contains("--color-brand:#123456", fixture.Css);
        Assert.Contains(".bg-brand{background-color:var(--color-brand)}", fixture.Css);
    }

    [Fact]
    public void App_config_overrides_library_config()
    {
        using var fixture = new BuildFixture(homeMarkup: """
            @page "/"

            <Card Khamsin="@("bg-brand")">Body</Card>
            """);
        fixture.SetLibraryConfig("""{ "colors": { "brand": "#123456" } }""");
        fixture.SetConfig("""{ "colors": { "brand": "#654321" } }""");

        var result = fixture.Build();
        Assert.True(result.ExitCode == 0, result.AllOutput);
        Assert.Contains("--color-brand:#654321", fixture.Css);
        Assert.DoesNotContain("--color-brand:#123456", fixture.Css);
    }
    [Fact]
    public void Configured_utilities_reach_the_generated_stylesheet()
    {
        using var fixture = new BuildFixture(homeMarkup: """
            @page "/"

            <h1 class="frame hover:frame stack-8">Home</h1>
            """);
        fixture.SetConfig("""{ "utilities": ["utilities/custom.css"] }""");
        WriteAppUtilities(fixture, """
            /* Application utility table. */
            @utility frame {
                border: 1px solid red; position: relative;
                --khamsin-path: frame;
            }
            @utility stack-* {
                gap: --spacing(--value(integer));
                --khamsin-path: stack;
            }
            """);

        var result = fixture.Build();
        Assert.True(result.ExitCode == 0, result.AllOutput);
        Assert.DoesNotContain("KHM002", result.AllOutput);

        var css = fixture.Css;
        Assert.Contains(".frame{border:1px solid red;position:relative}", css);
        Assert.Contains(".hover\\:frame:hover{", css);
        Assert.Contains(".stack-8{gap:calc(var(--spacing) * 8)}", css);
    }

    [Fact]
    public void Utility_edit_regenerates_the_stylesheet()
    {
        using var fixture = new BuildFixture(homeMarkup: """
            @page "/"

            <h1 class="frame">Home</h1>
            """);
        fixture.SetConfig("""{ "utilities": ["utilities/custom.css"] }""");
        WriteAppUtilities(fixture, "@utility frame {\n    border: 1px solid red;\n    --khamsin-path: frame;\n}");

        Assert.True(fixture.Build().ExitCode == 0, fixture.Build().AllOutput);
        var fixtureRef = fixture;
        Assert.Contains(".frame{border:1px solid red}", fixtureRef.Css, StringComparison.Ordinal);

        WriteAppUtilities(fixture, "@utility frame {\n    border: 2px solid blue;\n    --khamsin-path: frame;\n}");
        var rebuild = fixture.Build();
        Assert.True(rebuild.ExitCode == 0, rebuild.AllOutput);
        Assert.DoesNotContain("Skipping target \"KhamsinGenerateCss\"", rebuild.AllOutput, StringComparison.Ordinal);
        Assert.Contains(".frame{border:2px solid blue}", fixture.Css, StringComparison.Ordinal);
    }

    [Fact]
    public void Library_utilities_reach_the_app_stylesheet()
    {
        using var fixture = new BuildFixture(homeMarkup: """
            @page "/"

            <Card Khamsin="@("badge")">Body</Card>
            """);
        fixture.SetLibraryConfig("""{ "utilities": ["lib.css"] }""");
        var directory = Path.Combine(fixture.Root, "Lib");
        File.WriteAllText(Path.Combine(directory, "lib.css"), "@utility badge {\n    border: 1px solid currentColor;\n    --khamsin-path: badge;\n}");

        var result = fixture.Build();
        Assert.True(result.ExitCode == 0, result.AllOutput);
        Assert.Contains(".badge{border:1px solid currentColor}", fixture.Css, StringComparison.Ordinal);
    }

    [Fact]
    public void Invalid_utility_table_fails_the_build()
    {
        using var fixture = new BuildFixture(homeMarkup: """
            @page "/"

            <h1 class="text-lg">Home</h1>
            """);
        fixture.SetConfig("""{ "utilities": ["utilities/custom.css"] }""");
        WriteAppUtilities(fixture, "@utility broken {\n    no-placeholder-here\n}");

        var result = fixture.Build();
        Assert.True(result.ExitCode != 0, result.AllOutput);
        // The generator reports the malformed table as KHM005 at compile time; the task would
        // fail the build with its own error when compilation is not the first gate.
        Assert.Contains("KHM005", result.AllOutput);
    }

    private static void WriteAppUtilities(BuildFixture fixture, string table)
    {
        var directory = Path.Combine(fixture.Root, "App", "utilities");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "custom.css"), table);
    }
}
