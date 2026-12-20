using Khamsin.Extraction;

namespace Khamsin.Core.Tests;

/// <summary>Tests that swap the process-wide merge engine; they must not overlap other merges.</summary>
[CollectionDefinition(nameof(MergerStateCollection), DisableParallelization = true)]
public sealed class MergerStateCollection;

/// <summary>Merge behaviour that interactive pages lean on: caching, n-ary merges and reconfiguration.</summary>
public class RuntimeMergeTests
{
    [Fact]
    public void Nary_merge_matches_pairwise_merges()
    {
        string[] lists = ["px-4 py-2 bg-white", "hover:bg-ocean-600", "p-8", "px-2 bg-forest-600"];

        var pairwise = lists.Aggregate(string.Empty, KhamsinMerger.Merge);

        Assert.Equal(pairwise, KhamsinMerger.Merge(lists));
        Assert.Equal("hover:bg-ocean-600 p-8 px-2 bg-forest-600", KhamsinMerger.Merge(lists));
    }

    [Fact]
    public void Nary_merge_skips_empty_lists()
    {
        Assert.Equal("p-8", KhamsinMerger.Merge(["", null, "p-4", null, "p-8"]));
        Assert.Equal(string.Empty, KhamsinMerger.Merge(Array.Empty<string?>()));
    }

    [Fact]
    public void Single_list_resolves_its_own_conflicts()
    {
        Assert.Equal("p-8", KhamsinMerger.Merge("p-4 p-8", null));
        Assert.Equal("flex", KhamsinMerger.Merge(null, "flex"));
        Assert.Equal("p-4", KhamsinMerger.Merge("  p-4  ", null));
    }

    [Fact]
    public void Author_classes_are_kept_in_order_including_duplicates()
    {
        Assert.Equal("card card p-8", KhamsinMerger.Merge("card p-4 card", "p-8"));
    }

    [Fact]
    public void Ancestor_groups_shadow_descendants_per_variant()
    {
        Assert.Equal("p-4 md:p-6 md:py-1", KhamsinMerger.Merge("px-2 md:px-2 p-4", "md:p-6 md:py-1"));
    }

    [Fact]
    public void Cache_stays_bounded_while_cycling_many_combinations()
    {
        for (var i = 0; i < KhamsinMerger.GenerationSize * 3; i++)
            Assert.Equal($"w-[{i}px] p-2", KhamsinMerger.Merge($"p-4 w-[{i}px]", "p-2"));

        Assert.True(KhamsinMerger.CachedMergeCount <= KhamsinMerger.GenerationSize * 2 + 64,
            $"cache held {KhamsinMerger.CachedMergeCount} entries");
    }

    [Fact]
    public void Merges_are_consistent_across_threads()
    {
        var results = new string[64];
        Parallel.For(0, results.Length, i =>
        {
            for (var round = 0; round < 200; round++)
                results[i] = KhamsinMerger.Merge("rounded-md px-4 py-2 bg-white text-sm", (i + round) % 2 == 0 ? "px-6 bg-ocean-600" : "py-1");
        });

        Assert.All(results, result => Assert.True(
            result is "rounded-md py-2 text-sm px-6 bg-ocean-600" or "rounded-md px-4 bg-white text-sm py-1", result));
    }

    [Fact]
    public void Candidate_scan_keeps_parseable_tokens_from_razor_and_csharp()
    {
        const string source = """
            <div class="flex @(open ? "bg-ocean-600" : "hidden") w-(--panel)" Khamsin="@("p-4 md:p-8")">
                @Kx.When(active, "ring-2", "ring-0")
                <span class="not-a-utility hover:underline">Text</span>
            </div>
            @code { [KhamsinClasses] private const string Defaults = "rounded-md [scrollbar-width:thin]"; }
            """;

        var classes = ClassCandidateScanner.Scan(source, KhamsinEngine.Default);

        foreach (var expected in new[] { "flex", "bg-ocean-600", "hidden", "w-(--panel)", "p-4", "md:p-8", "ring-2", "ring-0", "hover:underline", "rounded-md", "[scrollbar-width:thin]" })
            Assert.Contains(expected, classes);

        Assert.DoesNotContain("not-a-utility", classes);
        Assert.DoesNotContain("@(open", classes);
    }
}

[Collection(nameof(MergerStateCollection))]
public class MergerReconfigurationTests
{
    [Fact]
    public void Reconfigure_replaces_the_engine_and_drops_cached_merges()
    {
        var previous = KhamsinMerger.ConfiguredEngine;
        try
        {
            KhamsinMerger.ConfiguredEngine = null;
            Assert.Equal("bg-white bg-brand", KhamsinMerger.Merge("bg-white", "bg-brand"));

            Assert.True(KhamsinConfig.TryParse("""{ "colors": { "brand": "#123456" } }""", out var config, out _));
            KhamsinMerger.Reconfigure(new KhamsinEngine(config!.ToTheme()));

            Assert.Equal("bg-brand", KhamsinMerger.Merge("bg-white", "bg-brand"));

            // Configure is first-wins and must not undo a development reconfiguration.
            Assert.True(KhamsinConfig.TryParse("{}", out var empty, out _));
            KhamsinMerger.Configure(empty!);
            Assert.Equal("bg-brand", KhamsinMerger.Merge("bg-white", "bg-brand"));
        }
        finally
        {
            KhamsinMerger.ConfiguredEngine = previous;
        }
    }
}
