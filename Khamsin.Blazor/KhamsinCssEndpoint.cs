using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.AspNetCore.Hosting;

namespace Khamsin;

/// <summary>
/// Fallback endpoint for Blazor Server apps that would rather serve the generated stylesheet from an
/// endpoint than from static web assets. The URL is not versioned, so responses are revalidated
/// (<c>no-cache</c>) against a content-hash ETag: unchanged CSS costs a 304, and a redeploy is picked
/// up on the next request instead of being pinned by a long-lived cache.
/// </summary>
public static class KhamsinCssEndpointExtensions
{
    /// <summary>Maps the generated Khamsin stylesheet.</summary>
    public static IEndpointRouteBuilder MapKhamsinCss(this IEndpointRouteBuilder endpoints, string pattern = "/khamsin.css")
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        if (!KhamsinCssProvider.TryLoad(endpoints.ServiceProvider, out var css))
            throw new InvalidOperationException(
                "khamsin.css was not found. Build the app with KhamsinEmitCss enabled (the default for web projects), or pass the CSS to MapKhamsinCss(pattern, css).");

        return endpoints.MapKhamsinCss(pattern, css);
    }

    /// <summary>Maps an explicit stylesheet body, useful for tests or custom pipelines.</summary>
    public static IEndpointRouteBuilder MapKhamsinCss(this IEndpointRouteBuilder endpoints, string pattern, string css)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        if (string.IsNullOrEmpty(pattern))
            throw new ArgumentException("A route pattern is required.", nameof(pattern));

        var payload = Encoding.UTF8.GetBytes(css);
        var etag = ComputeETag(payload);

        endpoints.MapGet(pattern, context => ServeAsync(context, payload, etag));

        return endpoints;
    }

    internal static string ComputeETag(byte[] payload)
        => $"\"{Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant()}\"";

    internal static async Task ServeAsync(HttpContext context, byte[] payload, string etag)
    {
        var response = context.Response;
        response.ContentType = "text/css; charset=utf-8";
        response.Headers.ETag = etag;
        response.Headers.CacheControl = "public,no-cache";

        if (MatchesETag(context.Request.Headers.IfNoneMatch, etag))
        {
            response.StatusCode = StatusCodes.Status304NotModified;
            return;
        }

        response.ContentLength = payload.Length;
        await response.Body.WriteAsync(payload.AsMemory(), context.RequestAborted).ConfigureAwait(false);
    }

    /// <summary>
    /// If-None-Match uses weak comparison: entries may be comma-separated within one header value and
    /// may carry the <c>W/</c> prefix that compression middleware adds.
    /// </summary>
    internal static bool MatchesETag(Microsoft.Extensions.Primitives.StringValues ifNoneMatch, string etag)
    {
        foreach (var header in ifNoneMatch)
        {
            if (string.IsNullOrEmpty(header))
                continue;

            foreach (var part in header.Split(','))
            {
                var candidate = part.Trim();
                if (candidate == "*")
                    return true;

                if (candidate.StartsWith("W/", StringComparison.Ordinal))
                    candidate = candidate.Substring(2);

                if (string.Equals(candidate, etag, StringComparison.Ordinal))
                    return true;
            }
        }

        return false;
    }
}

/// <summary>Locates the generated stylesheet for the endpoint fallback.</summary>
internal static class KhamsinCssProvider
{
    internal static bool TryLoad(IServiceProvider services, out string css)
    {
        css = string.Empty;

        var environment = services.GetService<IWebHostEnvironment>();
        if (environment != null)
        {
            if (TryReadEmbedded(typeof(KhamsinCssProvider).Assembly, out css) ||
                TryReadEmbedded(Assembly.GetEntryAssembly(), out css))
                return true;

            if (TryReadFile(environment.WebRootFileProvider, "khamsin.css", out css))
                return true;

            if (!string.IsNullOrEmpty(environment.WebRootPath) &&
                TryReadPath(Path.Combine(environment.WebRootPath, "khamsin.css"), out css))
                return true;

            if (!string.IsNullOrEmpty(environment.ContentRootPath))
            {
                var candidate = Path.Combine(environment.ContentRootPath, "wwwroot", "khamsin.css");
                if (TryReadPath(candidate, out css))
                    return true;
            }
        }

        if (TryReadEmbedded(typeof(KhamsinCssProvider).Assembly, out css) ||
            TryReadEmbedded(Assembly.GetEntryAssembly(), out css))
            return true;

        return TryReadPath(Path.Combine(AppContext.BaseDirectory, "khamsin.css"), out css);
    }

    private static bool TryReadEmbedded(Assembly? assembly, out string css)
    {
        css = string.Empty;
        if (assembly is null)
            return false;

        foreach (var name in assembly.GetManifestResourceNames())
        {
            if (!name.EndsWith("khamsin.css", StringComparison.OrdinalIgnoreCase))
                continue;

            using var stream = assembly.GetManifestResourceStream(name);
            if (stream is null)
                continue;

            using var reader = new StreamReader(stream, Encoding.UTF8);
            css = reader.ReadToEnd();
            return true;
        }

        return false;
    }

    private static bool TryReadFile(IFileProvider? provider, string path, out string css)
    {
        css = string.Empty;
        if (provider is null)
            return false;

        var file = provider.GetFileInfo(path);
        if (!file.Exists || file.IsDirectory)
            return false;

        using var stream = file.CreateReadStream();
        using var reader = new StreamReader(stream, Encoding.UTF8);
        css = reader.ReadToEnd();
        return true;
    }

    private static bool TryReadPath(string path, out string css)
    {
        css = string.Empty;
        if (!File.Exists(path))
            return false;

        css = File.ReadAllText(path, Encoding.UTF8);
        return true;
    }
}
