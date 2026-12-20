# Configuration

An optional `khamsin.json` next to the project file (change the path with the `KhamsinConfig`
MSBuild property). Editing it regenerates the stylesheet.

```json
{
  "dark": ".theme-dark",
  "spacing": "0.25rem",
  "colors": {
    "primary": "var(--primary)",
    "muted": { "DEFAULT": "var(--muted)", "foreground": "var(--muted-foreground)" }
  },
  "fonts":       { "display": "Georgia, serif" },
  "radius":      { "card": "1.25rem" },
  "shadows":     { "glow": "0 0 12px var(--primary)" },
  "textSizes":   { "display": ["2rem", "2.4rem"], "tiny": "0.6rem" },
  "eases":       { "snap": "cubic-bezier(0.8,0,0.2,1)" },
  "breakpoints": { "3xl": "112rem" },
  "containers":  { "content": "48rem" },
  "animations": {
    "pop": { "value": "pop 0.2s var(--ease-out)", "keyframes": { "from": "opacity:0", "to": "opacity:1" } }
  },
  "css": ["Theme/tokens.css", "app.css"],
  "utilities": ["utilities/custom.css"]
}
```

| Key | Effect |
| --- | --- |
| `dark` | Selector for `dark:` (default `.dark`), or `"media"` for `prefers-color-scheme`. |
| `colors` | A value, or shades where `DEFAULT` is the bare name (`bg-muted`, `bg-muted-foreground`). |
| `breakpoints` | Adds `3xl:` and `max-3xl:`. |
| `animations` | Adds `animate-pop`; keyframes are only emitted when used. |
| `css` | Stylesheets appended to `khamsin.css` as written. |
| `utilities` | Custom utility files (below). |

- Entries **merge over the defaults by name**: `primary` adds a color, `blue` replaces that palette.
- Values can be `var(…)` so runtime theming works; `/opacity` still applies.
- Names use lowercase letters, digits and dashes. Values may not contain `;` `{` `}` `@`.
  Errors fail the build (KHM005).

## Semantic tokens

```json
{ "colors": { "primary": { "DEFAULT": "var(--primary)", "foreground": "var(--primary-foreground)" } } }
```

Define `--primary` in your CSS (`:root`, `.theme-dark`) and `bg-primary`, `text-primary-foreground`
and `ring-primary/40` work, merge and re-theme without a rebuild.

## Bundled CSS

Files in `css` (relative to `khamsin.json`) are appended after the utilities, unchanged. Wrap rules
in `@layer base { … }` if utilities should override them; unlayered rules beat utilities. A listed
file that does not exist is a warning (KHM010).

## Custom utilities

Files in `utilities` use Tailwind v4's `@utility` syntax and extend the built-in set:

```css
@utility frame {
    border: 2px dashed var(--color-primary);
}

/* A name ending in -* takes a value through --value(). */
@utility stack-* {
    gap: --spacing(--value(integer));
}

@utility chip-* {
    background-color: --value("solid", "outline");

    @khamsin-values {
        solid    background-color:var(--color-primary)
        outline  background-color:transparent
    }
}
```

Custom utilities work with every variant, take part in conflict resolution and are checked like
built-ins.

| `--value(…)` form | Binds |
| --- | --- |
| `"solid", "outline"` | Fixed names |
| `integer`, `ratio` | Bare numbers, fractions |
| `--radius-*` | Theme tokens (`{v}` = key, `{tv}` = value) |
| `[length]`, `[*]` | Arbitrary values (typed, any) |
| `--spacing(--value(integer))` | The spacing scale |

A leading `-` in the name (`-pull-*`) allows negative values.

Advanced annotations (used by [`builtins.css`](../Khamsin.Core/Utilities/builtins.css)):

| Annotation | Purpose |
| --- | --- |
| `@khamsin-set --name { --key: value }` | Named value list for `--value(--name)` |
| `@khamsin-family name { … }` | Conflict-group tree |
| `--khamsin-path: name` | Conflict group (default: first property) |
| `& sel { … }` / `--khamsin-child: sel` | Rule for a child selector |
| `--khamsin-composes: filter` | Combine with other filter/backdrop/ring/mask/translate/scale utilities |
| `--khamsin-order: N` | Cascade order |
| `--khamsin-token: radius` (+ `-index`, `-template`) | Bind theme tokens |
| `--khamsin-template`, `--khamsin-arbitrary` | Declaration templates (`\|` stands for `;`) |
| `--khamsin-flags`, `--khamsin-infer` | Binding shapes and arbitrary-value inference |

Invalid annotations fail with a line number (KHM005). A name that clashes with a multi-family
built-in such as `text` or `bg` is a warning (KHM009).

## Libraries

A library's `khamsin.json` (including its `css` and `utilities`) is embedded in the assembly and
merged into every app that references it. Order, later wins by name:

1. Built-in defaults
2. Referenced libraries, by assembly name
3. The app's `khamsin.json`

The app registers its merged configuration at startup, so runtime merging knows custom tokens
(`bg-primary` replaces a default `bg-white`).
