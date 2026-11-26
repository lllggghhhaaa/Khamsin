# Configuration

An optional `khamsin.json` next to the project file (rename or relocate via the `KhamsinConfig`
MSBuild property; set it empty to disable). The analyzer, the generator and the MSBuild CSS task
all read it, and it is an incremental input: editing it regenerates the stylesheet once.

## Schema

```json
{
  "dark": ".theme-dark",
  "spacing": "0.25rem",
  "colors": {
    "primary": "var(--primary)",
    "muted": { "DEFAULT": "var(--muted)", "foreground": "var(--muted-foreground)" }
  },
  "fonts":      { "display": "Georgia, serif" },
  "radius":     { "card": "1.25rem" },
  "shadows":    { "glow": "0 0 12px var(--primary)" },
  "textSizes":  { "display": ["2rem", "2.4rem"], "tiny": "0.6rem" },
  "eases":      { "snap": "cubic-bezier(0.8,0,0.2,1)" },
  "breakpoints": { "3xl": "112rem" },
  "containers":  { "content": "48rem" },
  "animations": {
    "pop": { "value": "pop 0.2s var(--ease-out)", "keyframes": { "from": "opacity:0", "to": "opacity:1" } }
  },
  "css": ["Theme/tokens.css", "app.css"],
  "utilities": ["utilities/custom.css"]
}
```

Entries **merge over the built-ins by name**: adding `primary` keeps the palette, redefining
`ocean` replaces that ramp. Color entries are a string or a shade object (`DEFAULT` names the bare
token). Values may be `var(…)` references so runtime theming and dark flips work; `/opacity`
composes via `color-mix`. `breakpoints` entries become `x:` and `max-x:` variants; `animations`
feed `animate-{name}` and their keyframes are tree-shaken. The `dark` key is a selector prefix
(default `.dark`) or `"media"` for `prefers-color-scheme`.

Names are lowercase letters/digits/dashes; values must not contain `;`, `{`, `}`, `@`. Invalid
entries are **KHM005** build errors.

## CSS bundling

The optional `css` list points at stylesheets (relative to the configuration file) that ship
**inside the generated `khamsin.css`**, in a `base` cascade layer between the theme and the
utilities - so theme variables and hand-written rules load through the one stylesheet the app
already links (`MapKhamsinCss()` or the static asset), with no separate `tokens.css`/`app.css` files
to serve. The MSBuild task resolves the list into incremental inputs, so editing or deleting a
listed file regenerates the stylesheet even when no source file changed.

## Custom utilities

The optional `utilities` list points at stylesheet files (relative to the configuration file)
that **extend the built-in table**. Each file uses real CSS with Tailwind v4's `@utility` at-rule
and the `--value()` binding grammar - one block per utility:

```css
@utility frame {
    border: 2px dashed var(--color-primary);
    --khamsin-path: frame;
}

/* Functional names end in -*; declarations bind their values through --value(). */
@utility stack-* {
    gap: --spacing(--value(integer));
    --khamsin-path: stack;
}

@utility chip-* {
    background-color: --value("solid", "outline");
    --khamsin-path: chip;

    @khamsin-values {
        solid    background-color:var(--color-primary)
        outline  background-color:transparent
    }
}
```

`--value()` forms: quoted literals (fixed classes), theme namespaces (`--value(--radius-*)`
follows the `radius` tokens; `{tv}`/`{v}` in the declaration take the token's value/key),
`integer`/`ratio` for bare numbers and fractions, `[length]`-style hints for arbitrary values and
`[*]` for the arbitrary fallback. `--spacing(--value(integer))` binds through the spacing scale;
`calc(--value(integer) * 4)` scales bare numbers. A leading `-` in the name (`-pull-*`) makes the
utility negative.

Shared helpers:

- `@khamsin-set --name { --key: value }` declares a named list; rows are referenced with
  `--value(--name)` and their suffixes become the class values.
- `@khamsin-family name { @utility … { … } }` nests conflict groups into a tree; the property
  before the first colon derives the group otherwise, and `--khamsin-path` overrides it.
- `& sel { … }` blocks emit their own rule under the child selector.
- `--khamsin-composes: filter;` appends one of the engine's canonical composition tails
  (`filter`, `backdrop`, `ring`, `numeric`, `mask-*`, `translate-*`, `scale-*`) to the utility's
  declarations.
- `--khamsin-order: N;` overrides the cascade-order fallback (derived from file position
  otherwise); `--khamsin-flags` and `--khamsin-infer` map binding behavior and arbitrary-value
  inference.
- `--khamsin-template: …` and `--khamsin-arbitrary: …` supply a declaration template when it
  differs from the block's declarations (theme tokens and arbitrary-only utilities). A `|` in a
  one-line metadata value stands for `;`.
- `--khamsin-token: radius|shadow|text|ease|font|container|animation`, with optional
  `--khamsin-token-index: N` (where tokens are inserted among fixed values) and
  `--khamsin-token-template: …` for a spacing token whose template is a bare value.
- `--khamsin-child: > * + *;` emits the utility's declarations under that child selector.
- `--khamsin-flags: spacing, number, fraction, label, color, no-arbitrary, colored-shadow,
  number-to-length` selects binding shapes that have no `--value()` spelling.

Annotation values are validated while the sheet is parsed: an unknown `--khamsin-token`, a
non-numeric `--khamsin-order` or `--khamsin-token-index`, a duplicated `@khamsin-set` name or row,
and an unknown flag fail the sheet with a line-numbered error instead of being ignored. Reported
lines point at the offending declaration, and an unterminated block, comment or string fails at its
opening line.

Only these exact annotation names are consumed. A declaration such as `--khamsin-ring-width: 2px`
is emitted CSS: the engine's own `--khamsin-*` variables pass straight through. The built-in table
itself is written in this format (`Khamsin.Core/Utilities/builtins.css`), using `@khamsin-family`
trees for conflict groups, `@khamsin-values` for ordered maps and `--khamsin-composes` for the
canonical filter/backdrop/ring/mask/translate/scale tails.

Custom utilities are first-class: they work with every variant (`hover:frame`, `md:stack-4`),
participate in conflict resolution through their conflict group, join the closed class set (no
KHM002), and their `--khamsin-*` variables get `@property` registrations. The cascade position is
derived from the CSS properties the utility emits, matching the built-ins.

A custom stem that collides with a multi-family built-in (`text`, `border`, `bg`, …) or with
another custom utility warns as **KHM009** - classes still arbitrate after the built-ins, so
confirm the override is intended. Malformed sheets fail the build as **KHM005**; the files are
resolved into incremental inputs like `css`, so editing one regenerates the stylesheet.

## Runtime merging

The generator emits a `Khamsin.ThemeRegistration.g.cs` with a `[ModuleInitializer]` that calls
`KhamsinMerger.Configure(config)` - only in the entry assembly, so libraries never fight the app.
Without it, runtime conflict resolution would not know custom tokens (`bg-primary` would not
replace a default `bg-white`). First call wins.

## Library configurations

Every project runs the generator, including class libraries. A library with its own `khamsin.json`
embeds the document as a `[KhamsinConfig(Json = "…")]` assembly attribute. When an app references
that library, the app's generator and CSS task read the attribute and merge it under the app's own
configuration, so library tokens validate and emit without being copied into the app. The library's
`css` files travel the same way and land in the app's `base` layer, and its `utilities` tables ride
the attribute too, extending the app's registry.

The merge order is deterministic:

1. Khamsin's built-in defaults.
2. Referenced assemblies' configurations, in assembly-name order.
3. The current project's `khamsin.json`.

Later entries win by name, so an app can override a single library token without restating the
rest. This works the same for `ProjectReference` and `PackageReference` consumers.

## Example: semantic tokens

```json
{
  "dark": ".theme-dark",
  "colors": {
    "background": "var(--background)",
    "foreground": "var(--foreground)",
    "primary": { "DEFAULT": "var(--primary)", "foreground": "var(--primary-foreground)" }
  }
}
```

Define the variables in your own CSS (`:root` and `.theme-dark`) and `bg-primary`,
`text-muted-foreground`, `ring-destructive/40` build, validate, merge and re-theme instantly.
