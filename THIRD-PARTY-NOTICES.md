# Third-party notices

## Included in Khamsin

| Component | Source | License | Used in |
| --- | --- | --- | --- |
| Tailwind CSS theme values (palette, radius, shadow, blur, text, fonts) | [tailwindcss 4.1.18](https://github.com/tailwindlabs/tailwindcss) `theme.css` | MIT | `Khamsin.Core/DefaultTheme.cs`, `Khamsin.Core/Utilities/builtins.css` |
| Tailwind CSS Preflight rules | tailwindcss 4.1.18 `preflight.css` | MIT | `Khamsin.Core/CssEmitter.cs` |

## Repository only (not shipped)

| Component | Source | License | Used in |
| --- | --- | --- | --- |
| Tailwind CSS output fixtures | tailwindcss / @tailwindcss/cli 4.1.18 | MIT | `Khamsin.Core.Tests/TailwindFixtures` |
| Roslyn (`Microsoft.CodeAnalysis.*`) | NuGet | MIT | Generator and analyzer build, tests |
| MSBuild (`Microsoft.Build.*`) | NuGet | MIT | MSBuild task build |
| Microsoft.NET.Test.Sdk | NuGet | MIT | Tests |
| xunit, xunit.runner.visualstudio | NuGet | Apache-2.0 | Tests |
| Verify.Xunit | NuGet | MIT | Tests |

The `Khamsin` package has no third-party runtime dependencies.

## Tailwind CSS license

```
MIT License

Copyright (c) Tailwind Labs, Inc.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```
