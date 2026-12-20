using System.Text;
using Khamsin.HotReload;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Khamsin;

/// <summary>Registration for development hot reload of the generated stylesheet.</summary>
public static class KhamsinHotReloadExtensions
{
    private static readonly TimeSpan Heartbeat = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Adds the hot reload service. It does nothing unless the app runs in Development from its
    /// project directory (or <see cref="KhamsinHotReloadOptions.Enabled"/> says otherwise), so the
    /// call can stay in production code.
    /// </summary>
    public static IServiceCollection AddKhamsinHotReload(this IServiceCollection services, Action<KhamsinHotReloadOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        var options = services.AddOptions<KhamsinHotReloadOptions>();
        if (configure is not null)
            options.Configure(configure);

        services.TryAddSingleton<KhamsinHotReloadService>();
        services.AddHostedService(static provider => provider.GetRequiredService<KhamsinHotReloadService>());
        return services;
    }

    /// <summary>
    /// Maps the browser script, the change stream and the live stylesheet under
    /// <see cref="KhamsinHotReloadOptions.PathBase"/>. A no-op when hot reload is disabled.
    /// </summary>
    public static IEndpointRouteBuilder MapKhamsinHotReload(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var service = endpoints.ServiceProvider.GetService<KhamsinHotReloadService>();
        if (service is not { IsEnabled: true })
            return endpoints;

        var prefix = "/" + service.Options.PathBase.Trim('/');
        var script = Encoding.UTF8.GetBytes(KhamsinHotReloadScript.Build(service.Options.StylesheetNames));

        endpoints.MapGet(prefix + "/hot-reload.js", context =>
        {
            context.Response.ContentType = "text/javascript; charset=utf-8";
            context.Response.Headers.CacheControl = "no-cache";
            return context.Response.Body.WriteAsync(script, context.RequestAborted).AsTask();
        });

        endpoints.MapGet(prefix + "/live.css", context =>
        {
            context.Response.ContentType = "text/css; charset=utf-8";
            context.Response.Headers.CacheControl = "no-store";
            return context.Response.WriteAsync(service.GetCss(), context.RequestAborted);
        });

        endpoints.MapGet(prefix + "/events", context => StreamAsync(context, service));

        return endpoints;
    }

    /// <summary>Server-sent events: the current version on connect, then each new version.</summary>
    internal static async Task StreamAsync(HttpContext context, KhamsinHotReloadService service)
    {
        var response = context.Response;
        var cancellation = context.RequestAborted;
        response.ContentType = "text/event-stream";
        response.Headers.CacheControl = "no-cache";
        context.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();

        try
        {
            var known = service.Version;
            await response.WriteAsync("retry: 1000\n\n", cancellation).ConfigureAwait(false);
            if (known > 0)
                await WriteVersionAsync(response, known, cancellation).ConfigureAwait(false);

            await response.Body.FlushAsync(cancellation).ConfigureAwait(false);

            while (!cancellation.IsCancellationRequested)
            {
                try
                {
                    await service.WaitForChangeAsync(known, cancellation).WaitAsync(Heartbeat, cancellation).ConfigureAwait(false);
                    known = service.Version;
                    await WriteVersionAsync(response, known, cancellation).ConfigureAwait(false);
                }
                catch (TimeoutException)
                {
                    await response.WriteAsync(": ping\n\n", cancellation).ConfigureAwait(false);
                }

                await response.Body.FlushAsync(cancellation).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static Task WriteVersionAsync(HttpResponse response, int version, CancellationToken cancellation)
        => response.WriteAsync($"data: {version}\n\n", cancellation);
}
