# Tailwind compatibility

Khamsin implements the Tailwind utility and variant API - v3.4 plus the v4 core (masks, 3D
transforms, container queries, negation, v4 shadows, `data-open:`-style shorthands) - aligned with
Tailwind CSS **4.1.18** where the two overlap. Exact class lists live in
[utilities.md](utilities.md); configuration in [config.md](config.md). This page lists only what
Tailwind has that Khamsin does not, plus the deliberate behavioural differences.

The parser, arbitrary-value decoding, variant ordering, cascade layers and selected utility
declarations are covered by comparative tests against captured `tailwindcss@4.1.18` output (see
`Khamsin.Core.Tests/TailwindFixtures/README.md`). Those tests compare selectors, declarations,
media queries, layer order and rule order after normalising formatting and Tailwind's internal
`--tw-*` implementation variables.

## Not supported

**By design** - the closed-set model replaces them:

- Tailwind/JS config file, plugins, content scanning, `safelist` (use `[KhamsinManifest]` or
  `[KhamsinClasses]`), runtime class generation. The set of possible classes is closed at build
  time; dynamic choices go through `Kx.When`/`Kx.Variant`, whose literal branches are extracted.
- `@apply` and CSS-first `@theme` (the JSON config in khamsin.json covers theming).
- v4 scale renames (`shadow-2xs/xs`, `rounded-4xs`, remapped text sizes) - the v3 scale names stand.

**Behavioural differences** worth knowing:

- Unknown classes in typed positions (`Khamsin=`, `Kx.*`, `KhamsinClass` literals) are build
  errors (KHM002); in plain `class="…"` attributes they are silently ignored.
- `dark:` uses the class strategy by default; `"dark": "media"` in khamsin.json switches to
  `prefers-color-scheme`. Tailwind v4 defaults to the media strategy.
- `hover:` retains `:hover` and is wrapped in `@media (hover: hover)`, matching v4. `not-hover:`
  emits `:not(:hover)` but does not add Tailwind's second `@media not all and (hover: hover)`
  fallback rule.
- Group/peer variants use descendant/sibling selectors (`.group:hover .group-hover\:x`,
  `.peer:checked ~ .peer-checked\:x`) instead of v4's `:is(:where(.group) …)` form. The computed
  target is the same; the selector text is not.
- `aria-*` shorthands quote their value (`[aria-checked="true"]` vs v4's
  `[aria-checked=true]`); both are valid CSS attribute selectors. `open`/`not-open` use
  `[open]`/`:not([open])` rather than v4's `:is([open], :popover-open, :open)`.
- Arbitrary values use v4 type inference and hints: `text-[…]` arbitrates between colour and
  length, `border-[…]` between colour and width, `font-[…]` between family and weight, `bg-[…]`
  between image/colour/position/size, and so on. Explicit hints (`text-[length:…]`) win; unknown
  hints are stripped. Simple `calc()` expressions are preserved rather than evaluated.
- Gradients emit `color-mix`-based stops; drop-, inset- and text-shadows recolor through
  `--khamsin-*-color` variables rather than Tailwind's shadow-color machinery.
- Variants: `details-content:` is supported; `@min-[…]:` (arbitrary container size) and
  `group-not-*`/`peer-not-*` composition remain **not supported**.
- Trailing `!` (the v3 important form) is supported alongside the v4 leading form.
- Custom CSS is appended as authored. A top-level `@layer theme/base/components/utilities` block
  keeps its layer; unlayered rules stay unlayered (and therefore outrank utilities). Khamsin
  declares `@layer theme, base, components, utilities;` and does not emit Tailwind's internal
  `properties` layer.
- `space-*`/`divide-*-reverse` are not emitted (logical properties already handle row-reverse
  layouts).

## C# class lists and the removed lexical scanner

`[KhamsinClasses]` is the supported way to keep a closed class list in C#:

```csharp
public partial class Button
{
    [KhamsinClasses] private const string Defaults = "rounded-lg bg-ocean-600 px-4 py-2";
}
```

The source generator uses Roslyn semantics (`ForAttributeWithMetadataName`) and evaluates string
literals of every form, compile-time interpolation, concatenation, both ternary branches,
null-coalescing, constants and references to other annotated members. It handles private, public,
static and instance members and partial classes. Dynamic values produce **KHM008** and the whole
member contributes no classes.

**Breaking change:** the old public lexical scanner APIs (`CSharpSourceScanner` and the
`FindKxLiterals` / `FindKhamsinClassLiterals` / `FindClassCompositionLiterals` helpers) have been
deleted. Razor `@code`/`@functions` blocks are still supported: the generator parses the block text
and applies the same literal rules to `Cn`, `Kx` and `[KhamsinClasses]` members. The MSBuild task no
longer receives `SourceFiles`/`_KhamsinSource`; it reads manifests from compiled metadata only.

## Coming from a Tailwind build

1. **Delete the toolchain.** Remove `tailwind.config.js`, the `@tailwind`/PostCSS steps and npm.
   Reference the Khamsin package and serve `khamsin.css` (static web asset, or `app.MapKhamsinCss()`).
2. **Replace dynamic class strings.** `class="p-@size"` fails with KHM001. Use `Kx.When`/`Kx.Variant`
   so every alternative is a literal; keep runtime values in CSS variables (`w-(--w)` + `style="--w:…"`).
3. **Move C# class lists to `[KhamsinClasses]`.** Annotated fields/properties are evaluated
   semantically in code-behind and syntactically in `@code`; dynamic values are KHM008 in
   code-behind and simply contribute no classes in `@code`.
4. **Pick a dark strategy.** Default `dark:` emits `.dark <selector>`; `"dark": "media"` follows
   `prefers-color-scheme` (see [config.md](config.md)).
5. **Preflight is included.** With the theme, Khamsin emits a Tailwind-compatible preflight in
   the base layer: border-box sizing, zeroed margins/padding, reset borders, form controls that
   inherit typography. Utilities in the later layer still override it. Set app-wide element
   defaults (colors, fonts) with your own CSS in a layer block. Direct `CssEmitter` consumers can
   pass `includePreflight: false` when the host already ships a reset.
6. **Unknown utilities are KHM002 errors** in `Khamsin=`/`Kx.*` positions (see
   [analyzer-rules.md](analyzer-rules.md)); in plain `class` attributes they are ignored.
7. **`@apply` and plugins do not exist.** Write the rule by hand, or add a registry entry when the
   utility belongs in the closed set.

When moving from a hand-rolled merge helper: the later class wins within its conflict group even if
the earlier one has higher CSS specificity, so review deliberately stacked utilities of the same
family. Component defaults should live in a `[KhamsinClasses]` field so consumers can override them.

## Runtime API (no Tailwind equivalent)

| API | Purpose |
| --- | --- |
| `KhamsinClass` | Typed class value; implicit from `string`; `+`, `Merge`, `Join` with conflict resolution. |
| `Kx.When` / `Kx.Variant` | Literal-branch conditional / literal-option switch. |
| `KhamsinComponentBase` | `Khamsin` parameter for consumer overrides. |
| `[KhamsinManifest]` | Manual classes and render-tree edges for tree shaking. |
| `MapKhamsinCss()` | Endpoint fallback with ETag caching. |
