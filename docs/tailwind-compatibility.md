# Tailwind compatibility

Khamsin follows **Tailwind CSS 4.1.18**: class syntax, variants, default palette and scales.
Output is compared against real Tailwind output in `Khamsin.Core.Tests/TailwindFixtures`.

## Not supported by design

Khamsin decides the full class set at build time, so these have no equivalent:

| Tailwind | Khamsin instead |
| --- | --- |
| JS config, `@theme` | [`khamsin.json`](config.md) |
| Plugins, `@apply` | Custom utilities in `khamsin.json`, or plain CSS |
| Content scanning, `safelist` | Literal classes, `[KhamsinClasses]`, `[KhamsinManifest]` |
| Classes built from strings | `Kx.When`, `Kx.Variant`, `Cn.Of`, CSS variables |
| `space-*-reverse`, `divide-*-reverse` | Not emitted |

## Differences

- `dark:` uses a class (`.dark`) by default; set `"dark": "media"` for Tailwind's default.
- Unknown classes fail the build in `Khamsin=`, `Kx.*` and `Cn.*`; they are ignored in `class="…"`.
- Group and peer variants use `.group:hover .x` / `.peer:checked ~ .x` instead of
  `:is(:where(.group) …)`. Same elements match.
- `aria-*` shorthands quote values (`[aria-checked="true"]`); `open:` is `[open]` only.
- `not-hover:` and `not-group-hover:` drop the hover media guard: no extra
  `@media not all and (hover: hover)` rule.
- `;` in arbitrary values is allowed only inside quotes or `url()` (data URIs).
- `shadow-lg/20` sets the alpha of the built-in shadow colors with `oklab(from … l a b / 20%)`; a
  `shadow-{color}` utility keeps its own alpha.
- Gradients and colored shadows use `color-mix()` and `--khamsin-*` variables instead of `--tw-*`.
- `css` files from `khamsin.json` are appended as written, after the utilities.
- The `ink`, `sand`, `ocean`, `forest` and `ember` colors are Khamsin additions.

## Migrating from Tailwind

1. Remove `tailwind.config.js`, PostCSS and npm. Reference Khamsin and link `khamsin.css`.
2. Move theme settings to `khamsin.json`.
3. Replace built class strings (`class="p-@size"`) with `Kx.When` / `Kx.Variant`, and runtime
   values with CSS variables (`w-(--w)` + `style="--w: …"`).
4. Move class lists in C# to `[KhamsinClasses]` members.
5. Set `"dark": "media"` if you relied on Tailwind's default dark mode.
6. Replace `@apply` and plugins with custom utilities or plain CSS.

Preflight is included. When merging, the later class always wins within its group, regardless of
CSS specificity.
