# Diagnostics

| Id | Severity | Problem | Fix |
| --- | --- | --- | --- |
| KHM001 | Error | A class in `Khamsin=`, `Kx.*` or `Cn.*` is not a literal. | Use `Kx.When`, `Kx.Variant`, `Cn.Of` with literals, or a CSS variable (`w-(--w)`). |
| KHM002 | Error | A class in `Khamsin=`, `Kx.*`, `Cn.*` or a `KhamsinClass` value is unknown. | Fix the name. The code fix removes the token. |
| KHM003 | Warning | Two classes in one literal conflict (`p-2 p-4`); the later wins. | Remove one. Defaults vs. overrides in separate literals are fine. |
| KHM004 | Info | A component tag could not be resolved, so its classes are not collected. | Usually a missing `@using`. |
| KHM005 | Error | `khamsin.json` or a custom utility file is invalid. | See the line and column in the message. |
| KHM006 | Warning | A referenced library's configuration is invalid and was ignored. | Fix it in the library. |
| KHM007 | Warning | A `class="…"` token looks like a utility (`bg-…`, `mb-…`) but is unknown. | Likely a typo. |
| KHM008 | Error | A `[KhamsinClasses]` member is not a compile-time value; it contributes nothing. | Use literals, constants, interpolation of constants, `+`, `?:` or `??`. |
| KHM009 | Warning | A custom utility shares its name with a multi-family built-in (`text`, `bg`, …) or another custom utility. | Confirm the override is intended, or rename. |
| KHM010 | Warning | A file in the `css` list of `khamsin.json` does not exist. | Fix or remove the entry. |

The MSBuild task also reports manifest classes it cannot generate as KHM002 warnings and skips them.
