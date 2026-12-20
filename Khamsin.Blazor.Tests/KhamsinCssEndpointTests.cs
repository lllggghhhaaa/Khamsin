using System.Text;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace Khamsin.Blazor.Tests;

public sealed class KhamsinCssEndpointTests
{
    private static readonly byte[] Payload = Encoding.UTF8.GetBytes(".p-4{padding:1rem}");
    private static readonly string ETag = KhamsinCssEndpointExtensions.ComputeETag(Payload);

    private static async Task<HttpContext> Serve(string? ifNoneMatch = null)
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        if (ifNoneMatch is not null)
            context.Request.Headers.IfNoneMatch = ifNoneMatch;

        await KhamsinCssEndpointExtensions.ServeAsync(context, Payload, ETag);
        return context;
    }

    [Fact]
    public async Task Unversioned_url_is_revalidated_instead_of_cached_as_immutable()
    {
        var context = await Serve();

        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
        Assert.Equal("public,no-cache", context.Response.Headers.CacheControl.ToString());
        Assert.DoesNotContain("immutable", context.Response.Headers.CacheControl.ToString(), StringComparison.Ordinal);
        Assert.Equal(ETag, context.Response.Headers.ETag.ToString());
        Assert.Equal(Payload.Length, context.Response.Body.Length);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("W/{0}")]
    [InlineData("\"other\", {0}")]
    [InlineData("\"other\" , W/{0}")]
    [InlineData("*")]
    public async Task Matching_if_none_match_returns_304(string? format)
    {
        var header = format is null ? ETag : string.Format(format, ETag);

        var context = await Serve(header);

        Assert.Equal(StatusCodes.Status304NotModified, context.Response.StatusCode);
        Assert.Equal(0, context.Response.Body.Length);
    }

    [Theory]
    [InlineData("\"other\"")]
    [InlineData("\"other\", W/\"another\"")]
    public async Task Different_etags_return_the_stylesheet(string header)
    {
        var context = await Serve(header);

        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
        Assert.Equal(Payload.Length, context.Response.Body.Length);
    }
}
