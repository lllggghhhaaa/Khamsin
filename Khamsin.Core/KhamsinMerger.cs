using System.Collections.Concurrent;
using System.Text;

namespace Khamsin;

/// <summary>
/// Runtime class merge. Later classes win inside the same conflict group and variant set; a group
/// shadows its descendants (for example <c>p-4</c> removes <c>px-2</c>, but <c>px-2</c> does not
/// remove an earlier <c>p-4</c>).
/// <para>
/// The merge runs on every render, and interactive pages re-render on every event, so it is
/// cached at two levels. Each token is parsed once (the class set is closed, so this cache stays
/// small), and whole merges are kept in a two-generation cache: a hit in the old generation is
/// promoted, and only entries unused for a full generation are dropped. A page cycling through
/// more combinations than one generation holds keeps its hot entries instead of losing the whole
/// cache at once.
/// </para>
/// </summary>
public static class KhamsinMerger
{
    /// <summary>Entries per generation; at most twice this many merges are cached.</summary>
    internal const int GenerationSize = 2048;

    private const int MaxTokenEntries = 16384;

    private static readonly TokenInfo UnknownToken = new(string.Empty, string.Empty, isUtility: false);

    private static readonly ConcurrentDictionary<string, TokenInfo> Tokens = new(StringComparer.Ordinal);

    private static ConcurrentDictionary<MergeKey, string> _young = new();
    private static ConcurrentDictionary<MergeKey, string> _old = new();

    private static KhamsinEngine? _configured;

    [ThreadStatic] private static MergeScratch? _scratch;

    /// <summary>
    /// Registers a configuration-aware engine so merging resolves conflict groups for custom theme
    /// tokens (for example <c>bg-primary</c>) and custom utilities declared in the configuration.
    /// The first call wins: libraries generated against their own configuration must not fight the
    /// application's registration, so generated registrations only run in the entry assembly.
    /// </summary>
    public static void Configure(KhamsinConfig config)
    {
        if (config is null)
            throw new ArgumentNullException(nameof(config));

        if (Interlocked.CompareExchange(ref _configured, CreateConfiguredEngine(config), null) != null)
            return;

        ClearCache();
    }

    /// <summary>
    /// Replaces the merge engine unconditionally. Development hot reload calls this when the
    /// configuration changes on disk; ordinary code should rely on the generated registration.
    /// </summary>
    public static void Reconfigure(KhamsinEngine engine)
    {
        if (engine is null)
            throw new ArgumentNullException(nameof(engine));

        Volatile.Write(ref _configured, engine);
        ClearCache();
    }

    /// <summary>The engine merges resolve conflicts with.</summary>
    public static KhamsinEngine Engine => Volatile.Read(ref _configured) ?? KhamsinEngine.Default;

    /// <summary>
    /// Drops every cached merge and parsed token. Called after hot reload, when the code that
    /// produced earlier class lists or the configuration that classified them may have changed.
    /// </summary>
    public static void ClearCache()
    {
        Tokens.Clear();
        Volatile.Write(ref _young, new ConcurrentDictionary<MergeKey, string>());
        Volatile.Write(ref _old, new ConcurrentDictionary<MergeKey, string>());
    }

    /// <summary>The registered engine, or null when merges use the default theme.</summary>
    internal static KhamsinEngine? ConfiguredEngine
    {
        get => Volatile.Read(ref _configured);
        set
        {
            Volatile.Write(ref _configured, value);
            ClearCache();
        }
    }

    /// <summary>Number of cached merges, for diagnostics and tests.</summary>
    internal static int CachedMergeCount => Volatile.Read(ref _young).Count + Volatile.Read(ref _old).Count;

    private static KhamsinEngine CreateConfiguredEngine(KhamsinConfig config)
    {
        if (config.Utilities is not { Count: > 0 })
            return new KhamsinEngine(config.ToTheme());

        // The generated registration embeds sources already validated at build time; a parse
        // failure here means an assembly was built before its configuration was.
        if (!KhamsinEngine.TryParseUtilities(config.Utilities, out var definitions, out var errors))
            throw new InvalidOperationException(
                "Khamsin: the configured custom utilities are invalid; rebuild the application: " + string.Join(" ", errors));

        return new KhamsinEngine(config.ToTheme(), definitions);
    }

    public static string Merge(string? defaults, string? overrides)
    {
        var lower = defaults ?? string.Empty;
        var upper = overrides ?? string.Empty;
        if (lower.Length == 0)
            return upper.Length == 0 ? string.Empty : MergeOne(upper);

        return upper.Length == 0 ? MergeOne(lower) : MergeCached(lower, upper);
    }

    /// <summary>Merges any number of class lists in one pass; later lists win.</summary>
    public static string Merge(IReadOnlyList<string?> classLists)
    {
        if (classLists is null)
            throw new ArgumentNullException(nameof(classLists));

        switch (classLists.Count)
        {
            case 0:
                return string.Empty;
            case 1:
                return Merge(classLists[0], null);
            case 2:
                return Merge(classLists[0], classLists[1]);
        }

        // Merge is positional, so merging the joined list equals merging pairwise left to right,
        // without caching every intermediate result.
        var builder = new StringBuilder();
        foreach (var list in classLists)
        {
            if (string.IsNullOrEmpty(list))
                continue;

            if (builder.Length > 0) builder.Append(' ');
            builder.Append(list);
        }

        return Merge(builder.ToString(), null);
    }

    /// <summary>Merges a single list: deduplicates it and resolves its internal conflicts.</summary>
    private static string MergeOne(string classList)
    {
        // A single token cannot conflict with anything; skip the cache entirely.
        if (IsSingleToken(classList))
            return classList;

        return MergeCached(classList, string.Empty);
    }

    private static string MergeCached(string lower, string upper)
    {
        var key = new MergeKey(lower, upper);
        var young = Volatile.Read(ref _young);
        if (young.TryGetValue(key, out var cached))
            return cached;

        var old = Volatile.Read(ref _old);
        if (old.TryGetValue(key, out cached))
        {
            Store(young, key, cached);
            return cached;
        }

        var merged = MergeCore(lower, upper);
        Store(young, key, merged);
        return merged;
    }

    private static void Store(ConcurrentDictionary<MergeKey, string> young, MergeKey key, string value)
    {
        young[key] = value;
        if (young.Count < GenerationSize)
            return;

        // Promote: the full generation becomes the old one and the previous old one is dropped.
        // Only the thread that wins the swap rotates; losers just wrote into a retiring generation.
        if (Interlocked.CompareExchange(ref _young, new ConcurrentDictionary<MergeKey, string>(), young) == young)
            Volatile.Write(ref _old, young);
    }

    private static bool IsSingleToken(string value)
    {
        if (value.Length == 0 || char.IsWhiteSpace(value[0]) || char.IsWhiteSpace(value[value.Length - 1]))
            return false;

        for (var i = 1; i < value.Length - 1; i++)
            if (char.IsWhiteSpace(value[i]))
                return false;

        return true;
    }

    private static string MergeCore(string defaults, string overrides)
    {
        var engine = Engine;
        var scratch = _scratch ??= new MergeScratch();
        scratch.Reset();

        AppendTokens(engine, defaults, scratch);
        AppendTokens(engine, overrides, scratch);

        var tokens = scratch.Tokens;
        var infos = scratch.Infos;
        var keep = scratch.Keep;
        var seenGroups = scratch.SeenGroups;

        // Walk backwards so each decision only depends on what comes later: a utility survives
        // when no later utility with the same variants owns its group or one of its ancestor
        // groups. Author classes always survive. Linear in tokens x group depth.
        for (var i = tokens.Count - 1; i >= 0; i--)
        {
            var info = infos[i];
            if (!info.IsUtility)
            {
                keep.Add(true);
                continue;
            }

            keep.Add(!ClaimedByLater(seenGroups, info));
            seenGroups.Add(info.GroupKey);
        }

        var builder = new StringBuilder(defaults.Length + overrides.Length + 1);
        for (var i = 0; i < tokens.Count; i++)
        {
            // keep was filled back to front.
            if (!keep[tokens.Count - 1 - i])
                continue;

            if (builder.Length > 0) builder.Append(' ');
            builder.Append(tokens[i]);
        }

        return builder.ToString();
    }

    /// <summary>
    /// True when a later token with the same variant key owns this token's group or an ancestor of
    /// it (<c>p</c> claims <c>p/x</c>). Groups use <c>/</c> as the hierarchy separator.
    /// </summary>
    private static bool ClaimedByLater(HashSet<string> seenGroups, TokenInfo info)
    {
        if (seenGroups.Count == 0)
            return false;

        if (seenGroups.Contains(info.GroupKey))
            return true;

        var ancestors = info.AncestorKeys;
        for (var i = 0; i < ancestors.Length; i++)
            if (seenGroups.Contains(ancestors[i]))
                return true;

        return false;
    }

    private static void AppendTokens(KhamsinEngine engine, string classList, MergeScratch scratch)
    {
        foreach (var token in KhamsinEngine.Tokenize(classList))
        {
            scratch.Tokens.Add(token);
            scratch.Infos.Add(Classify(engine, token));
        }
    }

    private static TokenInfo Classify(KhamsinEngine engine, string token)
    {
        if (Tokens.TryGetValue(token, out var info) && info.Engine == engine)
            return info;

        info = engine.TryParse(token, out var parsed, out _)
            ? new TokenInfo(parsed.Entry.Group, ClassParser.BuildVariantKey(parsed), isUtility: true)
            : UnknownToken;

        // The utility set is closed, so only author classes can grow this cache without bound.
        if (Tokens.Count >= MaxTokenEntries) Tokens.Clear();

        info = info.WithEngine(engine);
        Tokens[token] = info;
        return info;
    }

    /// <summary>Parsed facts about one token, tied to the engine that classified it.</summary>
    private sealed class TokenInfo
    {
        public TokenInfo(string group, string variantKey, bool isUtility, KhamsinEngine? engine = null)
        {
            Group = group;
            VariantKey = variantKey;
            IsUtility = isUtility;
            Engine = engine;
            GroupKey = variantKey + "\u0001" + group;

            var ancestors = new List<string>();
            for (var i = group.Length - 1; i > 0; i--)
                if (group[i] == '/')
                    ancestors.Add(variantKey + "\u0001" + group.Substring(0, i));

            AncestorKeys = ancestors.ToArray();
        }

        public string Group { get; }

        public string VariantKey { get; }

        public bool IsUtility { get; }

        public KhamsinEngine? Engine { get; }

        /// <summary>Variant key and group combined: two tokens conflict only when both match.</summary>
        public string GroupKey { get; }

        public string[] AncestorKeys { get; }

        public TokenInfo WithEngine(KhamsinEngine engine)
            => ReferenceEquals(Engine, engine) ? this : new TokenInfo(Group, VariantKey, IsUtility, engine);
    }

    /// <summary>Per-thread buffers so a cache miss does not allocate its working lists.</summary>
    private sealed class MergeScratch
    {
        public readonly List<string> Tokens = [];
        public readonly List<TokenInfo> Infos = [];
        public readonly List<bool> Keep = [];
        public readonly HashSet<string> SeenGroups = new(StringComparer.Ordinal);

        public void Reset()
        {
            Tokens.Clear();
            Infos.Clear();
            Keep.Clear();
            SeenGroups.Clear();
        }
    }

    private readonly struct MergeKey : IEquatable<MergeKey>
    {
        private readonly string _defaults;
        private readonly string _overrides;
        private readonly int _hash;

        public MergeKey(string defaults, string overrides)
        {
            _defaults = defaults;
            _overrides = overrides;
            var hash = 17;
            hash = hash * 31 + StringComparer.Ordinal.GetHashCode(defaults);
            hash = hash * 31 + StringComparer.Ordinal.GetHashCode(overrides);
            _hash = hash;
        }

        public bool Equals(MergeKey other)
            => string.Equals(_defaults, other._defaults, StringComparison.Ordinal) &&
               string.Equals(_overrides, other._overrides, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is MergeKey other && Equals(other);

        public override int GetHashCode() => _hash;
    }
}
