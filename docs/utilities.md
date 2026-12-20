# Utilities

The built-in class set is defined in [`builtins.css`](../Khamsin.Core/Utilities/builtins.css).
`khamsin.json` can add tokens and utilities ([config](config.md)). Differences from Tailwind:
[compatibility](tailwind-compatibility.md).

Unknown classes are errors in `Khamsin=`, `Kx.*`, `Cn.*` and `KhamsinClass` values, and ignored in
plain `class="…"` attributes (those may be your own CSS).

## Syntax

| Form | Example |
| --- | --- |
| Variants | `md:hover:bg-blue-700` |
| Important | `!p-2` or `p-2!` |
| Negative | `-mt-4`, `-rotate-45` |
| Spacing | `p-4` (× `--spacing`, 0.25rem) |
| Fraction | `w-1/2` |
| Opacity | `bg-blue-600/50`, `bg-blue-600/[.35]`, `bg-blue-600/(--alpha)` |
| Line height | `text-sm/6`, `text-lg/loose`, `text-[14px]/[1.7]` |
| Interpolation | `bg-linear-to-r/oklch`, `bg-linear-45/srgb`, `bg-radial/oklch`, `bg-conic/longer` |
| Data URI | `bg-[url('data:image/svg+xml;utf8,…')]` (`;` only inside quotes or `url()`) |
| Any number | `rotate-50`, `skew-7`, `scale-115`, `duration-250`, `grow-3`, `col-2`, `columns-15`, `leading-7` |
| Shadow alpha | `shadow-lg/20`, `shadow/20`, `drop-shadow-md/50`, `text-shadow-sm/30` |
| Arbitrary value | `w-[280px]`, `grid-cols-[1fr_2fr]` (`_` = space, `\_` = `_`) |
| CSS variable | `w-(--panel)` |
| Arbitrary property | `[mask-type:luminance]`, `[--gap:2rem]` |

## Theme

| Tokens | Values |
| --- | --- |
| Colors | Tailwind v4 palette: `red` `orange` `amber` `yellow` `lime` `green` `emerald` `teal` `cyan` `sky` `blue` `indigo` `violet` `purple` `fuchsia` `pink` `rose` `slate` `gray` `zinc` `neutral` `stone` (50–950); Khamsin's `ink` `sand` `ocean` `forest` `ember`; `transparent` `current` `white` `black` |
| Spacing | `0` `0.5` `1`–`12`, `14`–`96`, plus any multiple of the base step |
| Radius | `xs` `sm` `md` `lg` `xl` `2xl` `3xl` `4xl` `full` `none`, bare `rounded` |
| Shadow | `2xs` `xs` `sm` `md` `lg` `xl` `2xl` `inner` `none`, bare `shadow` |
| Blur / drop-shadow | `xs` … `3xl` / `xs` … `2xl`, bare `blur` and `drop-shadow` |
| Text | `xs` … `9xl` with matching line heights |
| Breakpoints | `sm` 40rem, `md` 48rem, `lg` 64rem, `xl` 80rem, `2xl` 96rem |

Tokens are emitted as CSS variables (`--color-*`, `--spacing`, `--radius-*`, `--shadow-*`,
`--text-*`, `--font-*`, `--ease-*`, `--breakpoint-*`, `--container-*`) in `@layer theme`. Override
them in your own `:root` rule to re-theme without changing classes.

## Variants

| Group | Names |
| --- | --- |
| Breakpoints | `sm:` … `2xl:`, `max-sm:` … `max-2xl:`, `min-[600px]:`, `max-[600px]:` |
| Containers | `@sm:` … `@7xl:`, `@max-md:`, `@min-md:`, `@[475px]:`, `@min-[475px]:`, named `@md/sidebar:` (with `@container/sidebar`) |
| Pseudo-classes | `hover` `focus` `focus-visible` `focus-within` `active` `visited` `target` `disabled` `enabled` `checked` `indeterminate` `default` `required` `optional` `valid` `invalid` `user-valid` `user-invalid` `in-range` `out-of-range` `placeholder-shown` `autofill` `read-only` `read-write` `open` `empty` `inert` |
| Structure | `first` `last` `only` `odd` `even` `first-of-type` `last-of-type` `only-of-type` `nth-3` `nth-last-3` `nth-of-type-3` `nth-last-of-type-3` `nth-[2n+1]` `details-content` |
| Children | `*:` (direct children), `**:` (all descendants) |
| Pseudo-elements | `before` `after` `placeholder` `file` `marker` `selection` `first-line` `first-letter` `backdrop` |
| Attributes | `data-open` `data-[state=open]` `aria-expanded` (and other ARIA states) `aria-[sort=ascending]` |
| Has | `has-{state}` (`has-checked`), `has-[:checked]` |
| Negation | `not-{state}` (`not-hover`, `not-has-checked`), `not-[…]`, and wrappers: `not-md` `not-dark` `not-print` `not-supports-grid` `not-@md` |
| Group / peer / in | `group-{state}` / `peer-{state}` for any state above, `group-[.is-open]`, named `group-hover/card`; `in-{state}` and `in-[.dark]` match any ancestor without a marker class |
| Media | `dark` `print` `motion-safe` `motion-reduce` `contrast-more` `contrast-less` `portrait` `landscape` `forced-colors` `inverted-colors` `pointer-fine` `pointer-coarse` `pointer-none` `any-pointer-*` `noscript` |
| At-rules | `supports-grid` `supports-[display:grid]` `starting` `[@media(…)]` `[@supports(…)]` `[@container(…)]` |
| Arbitrary | `[&>li]` `[.is-open_&]` |
| Direction | `rtl` `ltr` |

`group`, `peer` and `group/{name}` are plain marker classes on the parent or sibling.

## Utilities

| Family | Utilities |
| --- | --- |
| Layout | `container` / `block` `inline*` `flex` `grid` `contents` `table` `table-*` `list-item` `flow-root` `hidden` `sr-only` / `static` `fixed` `absolute` `relative` `sticky` / `box-*` `float-*` `clear-*` `isolate` / `columns-*` `break-*` `aspect-*` `object-*` `overflow-*` `overscroll-*` `visible` `invisible` `collapse` / `box-decoration-*` |
| Position | `inset` `inset-x/y` `top` `right` `bottom` `left` `start` `end` / `z-*` |
| Flex & grid | `flex-*` `grow` `shrink` `basis-*` `order-*` / `grid-cols-*` `grid-rows-*` `col-*` `row-*` `grid-flow-*` `auto-cols/rows-*` / `gap-*` / `items-*` `justify-*` `justify-items-*` `justify-self-*` `content-*` `self-*` `place-*` (with `*-safe`, `*-baseline-last`) |
| Spacing | `p*` `m*` (all sides, logical `ps`/`pe`/`ms`/`me`) / `space-x/y-*` |
| Sizing | `w-*` `h-*` `size-*` `min-w/h-*` `max-w/h-*` (spacing, fractions, `auto` `full` `screen` `min` `max` `fit`, `dvh`/`svh`/`lvh`, container sizes) |
| Typography | `font-*` (family, weight, `font-stretch-*`) `text-*` (size, color, align, wrap) `leading-*` `tracking-*` `indent-*` / `italic` `uppercase` … / `underline` `decoration-*` `underline-offset-*` / `truncate` `whitespace-*` `break-*` `hyphens-*` / `list-*` `align-*` `line-clamp-*` / numeric variants (`tabular-nums` …) / `text-shadow-*` |
| Backgrounds | `bg-{color}` / `bg-linear-*` `bg-gradient-to-*` `bg-radial` `bg-conic` with `from-*` `via-*` `to-*` / `bg-{position,size,repeat,clip,origin,attachment}` / `bg-[url(…)]` |
| Borders | `border*` (width, color, style per side) / `rounded*` (per side and corner) / `divide-*` / `outline-*` / `ring-*` `inset-ring-*` |
| Effects | `shadow-*` `inset-shadow-*` (+ color) / `opacity-*` / `mix-blend-*` `bg-blend-*` |
| Filters | `blur` `brightness` `contrast` `grayscale` `hue-rotate` `invert` `saturate` `sepia` `drop-shadow`, and `backdrop-*` — all combine |
| Masks | `mask-{side}-from/to-*` `mask-radial-*` `mask-linear-*` `mask-conic-*` (any angle, negative too) `mask-[…]` `mask-none` / composite `mask-add` … `mask-exclude` / mode `mask-alpha` `mask-luminance` `mask-match` / `mask-type-*` / size `mask-auto` `mask-cover` `mask-contain` `mask-size-[…]` / position `mask-top-left` … `mask-bottom-right` `mask-position-[…]` / `mask-repeat*` `mask-no-repeat` / `mask-origin-*` `mask-clip-*` `mask-no-clip` |
| Transforms | `translate-*` `scale-*` `rotate-*` `skew-*` (2D and 3D) / `origin-*` `perspective-*` `backface-*` `transform-3d` |
| Motion | `transition-*` `duration-*` `delay-*` `ease-*` / `animate-{spin,ping,pulse,bounce}` / `animate-in` `animate-out` with `fade-*` `zoom-*` `slide-*` |
| Interactivity | `cursor-*` `select-*` `pointer-events-*` `resize-*` `appearance-*` `accent-*` `caret-*` `touch-*` `will-change-*` `scheme-*` `field-sizing-*` / `scroll-*` `snap-*` |
| Tables & SVG | `table-auto/fixed` `border-collapse/separate` `border-spacing(-x/y)-*` `caption-*` `empty-cells-*` / `fill-*` `stroke-*` |
| Containers | `@container`, `@container/{name}` |
