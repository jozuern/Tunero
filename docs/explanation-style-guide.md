# Explanation style guide

Every check, advisor item and tweak, including the changes the app builds at runtime, has one page per language in
`src/Optimizer.Core/Catalog/Docs/<lang>/<id>.md`. The docs lint (`DocLint`, run by `DocLintTests`) enforces the
structure below; a lint issue fails the tests in every configuration, so `dotnet test` reports what CI reports.

## Structure of a check or advisor item

| English | German | Notes |
|---|---|---|
| `# Title` | `# Titel` | may use `{{param}}` |
| `## Summary` | `## Zusammenfassung` | at most 200 characters per status or variant, shown in the list |
| *(generated)* What we found | *(generated)* Was wir gefunden haben | from the finding's facts, never written by hand |
| `## Why it matters` | `## Warum das wichtig ist` | mechanism, effect in games, conditions |
| `## How we detected it` | `## Wie wir es erkennen` | data source and how certain it is |
| `## How to fix` | `## So behebst du es` | numbered steps, vendor-specific through params |
| `## How to check the fix` | `## So prüfst du die Behebung` | usually: run the scan again |
| `## Sources` | `## Quellen` | numbered list (`1. <url>`) |

Conditional blocks, closed with `:::` and nestable: `::: status Problem,Ok` (the statuses Ok, Problem, Unsupported,
Unknown, Info), `::: variant smr` (a finding without a variant counts as `default`), `::: if param` (the param is set
and not empty), `::: ifnot param`.

## Structure of a tweak

| English | German | Notes |
|---|---|---|
| `# Title` | `# Titel` | |
| `## Summary` | `## Zusammenfassung` | at most 200 characters |
| `## How it works` | `## So funktioniert es` | what Windows normally does and what the setting changes |
| `## Why it can help` | `## Warum es helfen kann` | when that matters, in games or otherwise |
| `## Evidence` | `## Belege` | what the sources show; a disputed effect says so |
| `## Trade-offs & risks` | `## Nachteile & Risiken` | what you give up |
| `## When not to use it` | `## Wann du es nicht nutzen solltest` | |
| *(generated)* What changes, Undo | *(generated)* Was sich ändert, Rückgängig machen | from the catalog entry, never written by hand |
| `## Sources` | `## Quellen` | numbered list (`1. <url>`) |

## What the lint checks

- Both pages exist, with the title, every required section in the order above and no empty section. A generated heading written by hand fails.
- The summary length for every status and variant, once without and once with the text of every `::: if` block;
  a `{{param}}` counts as 8 characters.
- Every `[n]` in the text has an entry under Sources, and every entry is cited somewhere in the text. Every source of
  the tweak's catalog entry appears on both pages (the German page may link the de-de version).
- `"undocumented": true` in the catalog: both pages say that Microsoft (or the vendor) does not document the value
  (CONTRIBUTING, "Undocumented values"). A page of a tweak without that flag must not say so (a few pages that write
  about something else are listed in `DocLint.UndocumentedMentionAllowed`).
- App pages are named as the navigation rail names them in that language (the `Nav_` strings): "the Remove apps page",
  "the **Startup** page", "die Seite Apps entfernen". The lint reads every "the X page" and "die Seite X" (also der,
  dieser, eine, einer Seite); a page of another program that matches goes into `OtherPrograms` in `DocLintTests`.
- German says "du": the lint fails on "Ihnen" and the "Ihr" forms anywhere, also at a sentence start, where "Ihre"
  reads as "your" (name the noun instead: "Die Dienstnamen", not "Ihre Namen"), and on "Sie" inside a sentence. "Sie"
  at a sentence start ("it", "they") and text in German quotes („...“, a quoted Windows name) are left alone.
- Typography, as everywhere the user reads: no middle dots, en or em dashes, bullet characters (Markdown lists are
  fine) or ellipsis characters, and no "(s)" or "(e)" plurals.

## Writing rules

- Say only what is true. Strong words are fine when the facts carry them; a claim about an effect needs a source, and a disputed effect says so, also in the summary.
- Open every source before citing it, and cite only pages that support the claim.
- Give numbers (%, ms) only with a source, or as plain arithmetic (60 Hz = 16.7 ms).
- Explain the mechanism in three steps: what Windows normally does, what this setting changes, and when that matters in games.
- German: write natural German, not a word-for-word translation. A native speaker reviews it before a release.
- Menu paths use > (Settings > System).
