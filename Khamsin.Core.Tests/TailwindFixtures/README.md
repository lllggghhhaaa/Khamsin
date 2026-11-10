# Pinned Tailwind CSS v4 comparison fixtures

These fixtures are captured from **tailwindcss 4.1.18** and **@tailwindcss/cli 4.1.18**
(package-lock resolved from the `package.json` in this directory). They are the reference
for `TailwindComparisonTests` and must never be edited by hand: regenerate them with the
pinned CLI and copy the result back.

Environment used for capture: Node v24.19.0, npm 11.17.0, Windows.

## Regenerating

Each fixture has its own directory so the Tailwind CLI only scans that fixture's HTML.

```powershell
# parity and order use theme variables + utilities, without Preflight
cd Khamsin.Core.Tests/TailwindFixtures/parity
npm install
npx --no-install @tailwindcss/cli -i input.css -o output.tw.css --minify

cd ../order
npx --no-install @tailwindcss/cli -i input.css -o output.tw.css --minify

# layers uses the full Tailwind import (theme, base, components, utilities)
cd ../layers
npx --no-install @tailwindcss/cli -i input.css -o output.tw.css --minify
```

`input.css` in `parity` and `order`:

```css
@import "tailwindcss/theme" layer(theme);
@import "tailwindcss/utilities";
```

`input.css` in `layers`:

```css
@import "tailwindcss";
```

## What the fixtures prove

- `parity`: the declaration text, selectors, media queries, selector-list folding and
  emission order of a representative utility set.
- `order`: the relative order of every variant family (`not-*`, group/peer, structural
  pseudo-classes, interaction states, supports, `max-*`, `min-*`, breakpoints, arbitrary
  selectors).
- `layers`: Tailwind's effective cascade layer order when the full stylesheet is imported.

## Comparison normalisation

`TailwindComparisonTests` parses both stylesheets instead of comparing bytes, because
minified formatting and Tailwind's internal implementation variables are not part of the
public contract:

- comments, `@layer properties`, `@layer theme`, `@layer base` and trailing `@property`
  statements are stripped from the rule comparison;
- Tailwind's internal `--tw-*` declarations are dropped;
- `var(--tw-border-style)` is treated as `solid`, `var(--font-weight-bold)` as `700` and
  `var(--leading-tight)` as `1.25`, matching Khamsin's concrete declarations;
- `var(--tw-leading,var(--text-sm--line-height))` is treated as
  `var(--text-sm--line-height)`;
- whitespace around `calc()` operators, commas, parentheses, `*` and `/`, leading zeros,
  `:nth-child(2n)` vs `:nth-child(even)` and quoted attribute values are canonicalised.

Known, intentional selector differences outside the parity fixture (group/peer `:is()`
wrapping, `not-hover`'s extra media fallback, `open`/`data-*` shorthands) are documented in
the final report and are *not* asserted as equivalent.
