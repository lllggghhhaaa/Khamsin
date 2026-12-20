using System.Text.Json;

namespace Khamsin.HotReload;

/// <summary>
/// The browser side of hot reload. It listens for new stylesheet versions and rewrites the rules
/// of the linked Khamsin stylesheet in place, so the cascade position of the sheet is unchanged
/// and Blazor's enhanced navigation, which patches the document head, has no attribute to undo.
/// Pages without a matching link get the live sheet through <c>adoptedStyleSheets</c>.
/// </summary>
internal static class KhamsinHotReloadScript
{
    public static string Build(IEnumerable<string> stylesheetNames)
        => Template.Replace("__NAMES__", JsonSerializer.Serialize(stylesheetNames.ToArray()), StringComparison.Ordinal);

    private const string Template = """
        (() => {
          if (window.__khamsinHotReload) return;
          window.__khamsinHotReload = true;

          const script = document.currentScript;
          const base = new URL('.', script ? script.src : location.href);
          const names = __NAMES__;
          const applied = new WeakMap();
          let version = 0;
          let loaded = 0;
          let rules = null;
          let adopted = null;

          const matches = link => {
            try {
              const path = new URL(link.href, location.href).pathname;
              return names.some(name => path === '/' + name.replace(/^\//, '') || path.endsWith('/' + name.replace(/^\//, '')));
            } catch { return false; }
          };

          const load = async () => {
            if (loaded === version) return true;
            const target = version;
            const response = await fetch(new URL('live.css?v=' + target, base), { cache: 'no-store' });
            if (!response.ok) return false;
            const sheet = new CSSStyleSheet();
            sheet.replaceSync(await response.text());
            rules = Array.from(sheet.cssRules, rule => rule.cssText);
            loaded = target;
            return true;
          };

          const rewrite = sheet => {
            if (applied.get(sheet) === loaded) return;
            while (sheet.cssRules.length) sheet.deleteRule(sheet.cssRules.length - 1);
            for (const rule of rules) {
              try { sheet.insertRule(rule, sheet.cssRules.length); } catch { /* a rule this browser rejects */ }
            }
            applied.set(sheet, loaded);
          };

          const apply = async () => {
            if (!version || !(await load())) return;
            const links = Array.from(document.querySelectorAll('link[rel~="stylesheet"]')).filter(matches);
            let patched = false;
            for (const link of links) {
              if (link.sheet) {
                try { rewrite(link.sheet); patched = true; continue; } catch { /* cross-origin sheet */ }
              }
              link.addEventListener('load', apply, { once: true });
            }

            if (!patched && !links.length) {
              adopted ??= new CSSStyleSheet();
              adopted.replaceSync(rules.join('\n'));
              if (!document.adoptedStyleSheets.includes(adopted))
                document.adoptedStyleSheets = [...document.adoptedStyleSheets, adopted];
            }
          };

          const events = new EventSource(new URL('events', base));
          events.onmessage = event => {
            const next = parseInt(event.data, 10);
            if (next > 0 && next !== version) {
              version = next;
              apply().catch(error => console.warn('[khamsin] hot reload failed', error));
            }
          };

          const reapply = () => apply().catch(() => {});
          if (window.Blazor && typeof window.Blazor.addEventListener === 'function') {
            window.Blazor.addEventListener('enhancedload', reapply);
          } else {
            document.addEventListener('DOMContentLoaded', () => {
              if (window.Blazor && typeof window.Blazor.addEventListener === 'function')
                window.Blazor.addEventListener('enhancedload', reapply);
            });
          }
        })();
        """;
}
