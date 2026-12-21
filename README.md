# Khamsin

Tailwind-style utility CSS for Blazor, generated at build time in C#. No Node, npm or PostCSS.

- **Tailwind syntax and defaults** – v4 class names, variants and theme (palette, scales).
- **Only what you render** – the stylesheet holds the classes of the components your app uses.
- **Overridable components** – consumer classes replace conflicting defaults at runtime.
- **Checked at build time** – unknown or dynamic classes are compiler diagnostics.

Not affiliated with Tailwind CSS.

## Quick start

Requires .NET 10.

```xml
<PackageReference Include="Khamsin" Version="0.6.0" />
```

Add it to every project with Khamsin classes. Libraries get class manifests; the app gets
`khamsin.css`. Link it:

```html
<link rel="stylesheet" href="khamsin.css" />
```

Or serve it from an endpoint (Blazor Server):

```csharp
app.MapKhamsinCss();
```

## Components

```razor
@* PrimaryButton.razor *@
@inherits KhamsinComponentBase

<button class="@(Defaults + Khamsin)">@ChildContent</button>
```

```csharp
// PrimaryButton.razor.cs
public partial class PrimaryButton
{
    [KhamsinClasses] private const string Defaults = "bg-blue-600 px-4 py-2 rounded-md text-white";
}
```

```razor
<PrimaryButton Khamsin="px-6">Save</PrimaryButton>   @* px-6 replaces px-4 *@
```

## Writing classes

Every class must be a literal so the build can find it. For dynamic choices:

| Need | Use |
| --- | --- |
| Condition | `Kx.When(compact, "p-2", "p-4")` |
| Switch on a value | `Kx.Variant(size, ("sm", "px-2"), ("lg", "px-6"))` |
| clsx-style composition | `Cn.Of("p-4", (primary, "bg-blue-600"), compact ? "p-2" : "p-8")` |
| Runtime values | `w-(--panel)` with `style="--panel: 18rem"` |
| Class lists in C# | `[KhamsinClasses]` on a const, field or property |

String interpolation, concatenation of variables, or any other runtime string in `Khamsin=`,
`Kx.*` or `Cn.*` is a build error (KHM001).

## How it works

1. A source generator reads `.razor` files and records each component's classes and the
   components it renders.
2. After compile, an MSBuild task starts from the components the app renders, follows them through
   referenced libraries, and writes `khamsin.css` with only those classes, plus the theme,
   preflight and any CSS listed in `khamsin.json`.
3. At runtime, `KhamsinClass` merges defaults and overrides using the same utility registry.

The task is incremental: unchanged inputs skip it, and identical output is not rewritten.

## Hot reload

`dotnet watch` applies Razor and C# edits without running the build, so the stylesheet would miss
new classes. Khamsin regenerates it at runtime in Development instead:

```csharp
builder.Services.AddKhamsinHotReload();   // no-op outside Development
app.MapKhamsinHotReload();
```

```razor
<link rel="stylesheet" href="khamsin.css" />
<KhamsinHotReload />                        @* renders nothing when disabled *@
```

The service watches the project, referenced component libraries and `khamsin.json` (with its CSS
and utility files). On a change it rescans only the files that moved, regenerates the stylesheet
and the browser rewrites the rules of the linked `khamsin.css` in place: no page reload, and it
survives enhanced navigation. Configuration edits also update runtime merging (`bg-brand` vs
`bg-white`). The development stylesheet is a superset (every manifest plus every utility-shaped
token in the sources); the build still produces the pruned one for production.

Options (`AddKhamsinHotReload(o => ...)`): `Enabled`, `ProjectDirectory`, `AdditionalDirectories`,
`WatchProjectReferences`, `ConfigPath`, `StylesheetNames`, `PathBase`, `Debounce`, `Minify`.

## Runtime merging

`Khamsin=` overrides, `Cn`, `Kx` and `KhamsinClass +` all resolve through `KhamsinMerger`, which
interactive pages hit on every render. Tokens are parsed once, merges are cached in two
generations (hot combinations survive when a page cycles through many), and conflict resolution
is linear in the number of classes. `KhamsinClass.Join` and `KhamsinMerger.Merge(lists)` merge
any number of lists in one pass.

## MSBuild properties

| Property | Default | Purpose |
| --- | --- | --- |
| `KhamsinEmitCss` | `true` for apps | Generate the stylesheet in this project. |
| `KhamsinMinify` | `true` | Set `false` for readable CSS. |
| `KhamsinCssFileName` | `khamsin.css` | Output file name. |
| `KhamsinCssOutputPath` | `obj/…/khamsin.css` | Output location. |
| `KhamsinRegisterStaticWebAsset` | `true` | Serve the file as a static web asset. |
| `KhamsinAddRazorAdditionalFiles` | `true` | Feed `**/*.razor` to the generator. |
| `KhamsinConfig` | `khamsin.json` | Configuration file. |

## Documentation

- [Utilities and variants](docs/utilities.md)
- [Configuration (`khamsin.json`)](docs/config.md)
- [Tailwind compatibility and migration](docs/tailwind-compatibility.md)
- [Diagnostics](docs/analyzer-rules.md)

## Development

```powershell
dotnet build Khamsin.slnx
dotnet test Khamsin.slnx
dotnet pack Khamsin/Khamsin.csproj -c Release
```

Requires the .NET 10 SDK or later. Without the .NET 10 runtime, run tests with
`DOTNET_ROLL_FORWARD=LatestMajor`.

| Project | Contents |
| --- | --- |
| `Khamsin.Core` | Engine: parser, registry, theme, emitter, merge |
| `Khamsin.Generators` | Source generator, analyzer, code fix |
| `Khamsin.Build` | MSBuild task |
| `Khamsin.Blazor` | Runtime: `KhamsinClass`, `Kx`, `Cn`, `MapKhamsinCss` |
| `Khamsin` | NuGet package |
| `Sample.App`, `Sample.Lib` | Sample Blazor app and component library |

## License

Apache 2.0 – see [LICENSE](LICENSE). Third-party notices: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
