using Khamsin;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddHttpClient();
builder.Services.AddHttpContextAccessor();

// Development only: regenerates khamsin.css as sources change, without a rebuild.
builder.Services.AddKhamsinHotReload();

var app = builder.Build();

app.UseStaticFiles();
app.UseAntiforgery();

// Demonstrates the endpoint fallback alongside the static web asset: same generated stylesheet,
// served with a content-hash ETag and a revalidating (no-cache) policy at a custom route.
app.MapKhamsinCss("/khamsin-endpoint.css");
app.MapKhamsinHotReload();

app.MapRazorComponents<Sample.App.Components.App>().AddInteractiveServerRenderMode();

app.Run();
