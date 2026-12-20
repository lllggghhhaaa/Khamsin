using Khamsin.HotReload;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Khamsin;

/// <summary>
/// Renders the hot reload script when hot reload is enabled, and nothing otherwise. Place it in
/// the document, after the Khamsin stylesheet link (for example in <c>App.razor</c>'s head).
/// </summary>
public sealed class KhamsinHotReload : ComponentBase
{
    [Inject] private IServiceProvider Services { get; set; } = default!;

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        if (Services.GetService(typeof(KhamsinHotReloadService)) is not KhamsinHotReloadService { IsEnabled: true } service)
            return;

        // Relative to <base href>, so apps hosted under a path base work unchanged.
        builder.OpenElement(0, "script");
        builder.AddAttribute(1, "src", service.Options.PathBase.Trim('/') + "/hot-reload.js");
        builder.CloseElement();
    }
}
