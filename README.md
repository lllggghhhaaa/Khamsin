# Khamsin

Khamsin is a build-time utility-CSS engine for Blazor. Components expose a dedicated `Khamsin`
parameter; the engine generates a minimal static stylesheet from the classes your app and its used
components actually contain, and merges library defaults with consumer overrides at runtime using
the same registry.

It is written from scratch in C#. It does not run Node, npm or another CSS toolchain, and it uses the
widely documented Tailwind-compatible class syntax without being affiliated with Tailwind CSS.

## Compatibility

The Tailwind utility and variant API — v3.4 plus the v4 core (masks, 3D transforms, container
queries, negation, v4 shadows, attribute shorthands) — with an optional `khamsin.json` theme
config. The JS toolchain, config file, plugins and `@apply` are intentionally replaced by the
closed build-time model. See [docs/utilities.md](docs/utilities.md),
[docs/config.md](docs/config.md) and [docs/tailwind-compatibility.md](docs/tailwind-compatibility.md).

```razor
<PrimaryButton Khamsin="@("px-6")">Save</PrimaryButton>
```

```razor
@inherits KhamsinComponentBase

<button class="@(Defaults + Khamsin)">@ChildContent</button>
```

```csharp
// PrimaryButton.razor.cs
public partial class PrimaryButton
{
    [KhamsinClasses]
    private const string Defaults = "bg-ocean-600 px-4 py-2 rounded-md text-white";
}
```

The consumer's `px-6` wins over the default `px-4` at runtime; the stylesheet contains both because
both are statically reachable.

## Install

```xml
<PackageReference Include="Khamsin" Version="0.4.0" />
```

The package carries the runtime (`lib/net8.0`), the analyzer and manifest generator
(`analyzers/dotnet/cs`), the MSBuild task (`tasks/net8.0`) and the
`buildTransitive` props/targets. Reference it from every project whose components use Khamsin classes;
libraries get manifests, the executable or web project gets the stylesheet.

The generated stylesheet also bundles the theme, a Tailwind-compatible preflight, and any CSS listed
under `css` in `khamsin.json`, including stylesheets contributed by referenced libraries. Listed
stylesheets are incremental inputs: editing or deleting one regenerates the stylesheet even when no
source file changed.

Serve the generated file like any other static asset:

```html
<link rel="stylesheet" href="khamsin.css" />
```

For Blazor Server you can serve it from an endpoint instead, which uses an embedded copy with a
content hash and a one-year immutable cache policy:

```csharp
app.MapKhamsinCss();
```

## How the build works

1. The source generator reads `.razor` files as `AdditionalFiles` and emits a
   `[KhamsinManifest(Classes = "…", Uses = new[] { typeof(A) })]` part for every component, plus one
   assembly-level manifest for `Kx`/`Cn` literals and `[KhamsinClasses]` members. The attribute path
   is semantic Roslyn evaluation, never text scanning. Generic components (`@typeparam`) keep their
   manifest on the real generic type and are referenced as open generics such as
   `typeof(Picker<>)`.
2. After `CoreCompile`, the MSBuild task opens the consumer assembly and finds the components it
   renders through `RenderTreeBuilder.OpenComponent<T>` metadata. It also scans copy-local
   implementation assemblies, because reference assemblies omit method bodies; this recovers
   manifests and component edges from packages, including older packages whose generic components
   carry manifests on a non-generic stub.
3. It follows each component's `Uses` transitively through referenced assemblies, supplemented by
   per-type `OpenComponent<T>` edges read from IL, adds the consumer assembly's own manifests, and
   writes `obj/<configuration>/<tfm>/khamsin.css` containing only those classes. Components from a
   library that the app never renders contribute nothing.
4. The file is registered as a static web asset (and copied to the output for other project types).

The generated theme also registers Khamsin's internal `--khamsin-*` composition variables with
`@property { syntax: "*"; inherits: false }`. A transform, filter or mask set on a parent therefore
does not leak into descendants that compose the same variable; a `var(…, fallback)` alone cannot
prevent inheritance once the variable is set.

Output is minified by default. Setting `KhamsinMinify` to `false` writes indented CSS with one
declaration per line; the class set and ordering are identical in both forms.

The task is incremental: a no-op build skips it, and identical CSS is not rewritten.

### MSBuild properties

| Property | Default | Purpose |
| --- | --- | --- |
| `KhamsinEmitCss` | `true` for web/executable projects, `false` otherwise | Emit the stylesheet for this project. |
| `KhamsinMinify` | `true` | Write minified CSS; set `false` for indented output while debugging. |
| `KhamsinCssFileName` | `khamsin.css` | File name registered as a static asset. |
| `KhamsinCssOutputPath` | `$(IntermediateOutputPath)$(KhamsinCssFileName)` | Override the generated file location. |
| `KhamsinRegisterStaticWebAsset` | `true` | Register the file with the static web asset pipeline. |
| `KhamsinAddRazorAdditionalFiles` | `true` | Feed `**/*.razor` to the generator. |
| `KhamsinConfig` | `khamsin.json` | Theme/token configuration file; see [docs/config.md](docs/config.md). |
| `KhamsinTaskAssembly` | set by the package | Task assembly path; used by repository samples. |

## The closed class set

Every class that can render must be a literal in the source:

```razor
<div Khamsin="p-4 md:p-6">…</div>
```

Dynamic choices go through the literal-based helpers, which are equally extractable:

```razor
<div Khamsin="@Kx.When(compact, "p-2", "p-4")">…</div>
<div Khamsin="@Kx.Variant(size, ("sm", "px-2"), ("lg", "px-6"))">…</div>
```

Runtime values use CSS custom properties, not string building:

```razor
<div Khamsin="w-(--panel)" style="--panel: 18rem;">…</div>
```

For clsx-style composition there is `Cn.Of(...)`, which accepts strings, booleans, condition
tuples, nested collections and `KhamsinClass` values, filters to the truthy parts and resolves
conflicts last-wins — every string in it must still be a literal so the build can extract it:

```razor
<div class="@Cn.Of("p-4", compact ? "p-2" : "p-8", (primary, "bg-ocean-600"))">…</div>
```

Closed class lists can also live in C#. Annotate a field or property with `[KhamsinClasses]`; the
source generator evaluates literals, verbatim/raw strings, compile-time interpolation, concatenation,
ternaries, null-coalescing and references to constants or other annotated members:

```csharp
[KhamsinClasses] private const string Defaults = "rounded-lg border bg-white p-4";
[KhamsinClasses] private static string Pair => Defaults + " shadow-md";
```

Dynamic values in code-behind are reported as KHM008 and contribute no partial classes. Members can
live in a `.razor.cs` partial class or directly in a Razor `@code`/`@functions` block; the generator
parses those blocks itself because they are not part of the compilation until the Razor compiler
runs.

Interpolation, concatenation and variables flowing into `Khamsin` or `Kx.*` fail the build with
KHM001. See [docs/utilities.md](docs/utilities.md) for the supported classes and variants and
[docs/analyzer-rules.md](docs/analyzer-rules.md) for the diagnostics.

## Repository layout

```
Khamsin.Core/            netstandard2.0 engine: parser, registry, theme, emitter, merge
Khamsin.Generators/      netstandard2.0 incremental generator, analyzer and code fix
Khamsin.Build/           net8.0 MSBuild task
Khamsin.Blazor/          net8.0 runtime: KhamsinClass, Kx, merge cache, MapKhamsinCss
Khamsin/                 packaging-only metapackage
Khamsin.Core.Tests/      engine tests
Khamsin.Generators.Tests/ generator, analyzer and manifest tests
Khamsin.Blazor.Tests/    runtime tests
Khamsin.Build.Tests/     MSBuild integration tests
Sample.Lib/              sample Razor class library
Sample.App/              sample Blazor Server app
docs/                   utilities, config, Tailwind compatibility and migration, analyzer rules
```

Every project lives in the repository root and is listed in `Khamsin.slnx`.

## Building and testing

```bash
dotnet build Khamsin.slnx
dotnet test Khamsin.slnx
dotnet pack Khamsin/Khamsin.csproj -c Release
```

Two environment notes:

- The test projects target `net8.0` and reference `Microsoft.AspNetCore.App`. On a machine without
  the ASP.NET Core 8.0 runtime, run the tests with `DOTNET_ROLL_FORWARD=LatestMajor`.

Coming from a Tailwind build? [docs/tailwind-compatibility.md](docs/tailwind-compatibility.md)
lists the differences and the migration steps.

## License

Apache License 2.0 — see [LICENSE](LICENSE).
