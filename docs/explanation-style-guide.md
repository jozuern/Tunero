# Explanation style guide

Every check and every tweak, including the changes the app builds at runtime, has one page per language in
`src/Optimizer.Core/Catalog/Docs/<lang>/<id>.md`. The docs lint (`DocLint`, run by `DocLintTests`) enforces the
structure below; a lint issue fails the tests in every configuration, so `dotnet test` reports what CI reports.

The files keep the order of the tables below. The app shows the sections in another one, so that the reader gets to the
next step first:

- a check: Summary, What we found, How to fix, How to check the fix, Why it matters, How we detected it, Sources;
- a tweak: Summary, Trade-offs & risks, When not to use it, Why it can help, Evidence, How it works, What changes, Undo,
  Sources. In the full view What changes comes right after the Summary.

The steps of a check are written for its problem. For any other result the app changes what it shows:

- **Worth a look (Info):** the sections are called "What you can do" and "How to check".
- **Passed (Ok) or not for this hardware (Unsupported):** no steps, unless the section has a block of its own for it
  (`::: status Ok`) that says more than "Nothing to do.". That sentence always has these words, in German
  "Nichts zu tun.".
- **Could not be checked (Unknown):** "What you can do" first says how to get an answer (`shared.unread.md`) and offers the
  steps only "if you look yourself and find the problem". A page with a better answer has it in a `::: status Unknown`
  block; the app then shows the section as it stands.

So no section may count on the one before it in the file ("as described above").

## Structure of a check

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
and not empty), `::: ifnot param`, `::: goal gaming` and `::: goal everyday,battery,quiet` (the goal of the active usage
profile; a report and the search use `gaming`). An office PC reads nothing about frame rates: where a sentence speaks of
playing and a profile without games lists the check (`profiles.json`), the page has both blocks.

A step inside a block starts with `1.`, as do the steps around it: Markdown counts them, so a step that is left out leaves
no gap.

Params every page of a check can use, besides those of its own check (`CommonParams`):

| Param | Set |
|---|---|
| `board`, `supportUrl` | the mainboard, and its maker's (or the PC maker's) support page |
| `biosKey` | the key that opens the BIOS, where the maker's manual names it |
| `laptop`, `laptopApp` | this is a laptop, and its maker's control program |
| `encrypted`, `encryptionUnknown` | the Windows drive is encrypted; it could not be read, or the protection is paused. Neither: not encrypted |
| `bitLockerPage` | this edition has the page that pauses BitLocker (not Windows Home) |
| `notElevated` | the scan ran without administrator rights. The released app always has them, so "start Tunero as administrator" only stands inside `::: if notElevated` |
| `fix` | the result has a Fix button |
| `biosRestart`, `flashTool` | Tunero can restart into the BIOS (UEFI); the update tool in the BIOS of this board |

Text that several pages share stands once in `shared.<name>.md` of each language: `::: include recoveryKey 3 4` puts the
step about the recovery key there and gives its sources the page's numbers 3 and 4. Every page with a step in the BIOS has
it before that step.

The website shows the same pages without the app around them. So a text names the place ("the list in Tunero", "the
**Startup** page in Tunero", "choose **Ignore this result** in Tunero") instead of "above" or "this app", and "How to fix"
has a way by hand next to the **Fix** button. The website also lists every result of a check by its status: where the
variants of a summary have different ones, each stands in its own `::: status` block, the usual status first.

Every variant of a check needs a line in `Catalog/Data/findings.json`: who does the fix, how long it takes, what it costs,
what can go wrong and where a button leads, or its name under `noSteps` when there is nothing to do.

A check whose results are not all about the same thing can have other titles: between the `# Title` line and the
first section, a block with a `# ` line of its own ("::: variant vsync", "# V-Sync is forced on for every game", ":::").
The search and the website use the first title.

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
- The summary length for every status, variant and goal, once without and once with the text of every `::: if` block;
  a `{{param}}` counts as 8 characters.
- On a check's page: the summary for OK and Unknown states a result, not what the check is for (it does not start with
  "Checks", "Shows", "Compares" and the like, "Prüft", "Zeigt" in German); it has a text without params for a check that
  could not run; a goal without gaming gets a text wherever gaming does; the **Fix** button is only named inside `::: if fix`,
  and "as administrator" only inside `::: if notElevated`; no "No action needed".
- Every `[n]` in the text has an entry under Sources, and every entry is cited somewhere in the text. Every source of
  the tweak's catalog entry appears on both pages (the German page may link the de-de version).
- `"undocumented": true` in the catalog: both pages say that Microsoft (or the vendor) does not document the value
  (CONTRIBUTING, "Undocumented values"). A page of a tweak without that flag must not say so (a few pages that write
  about something else are listed in `DocLint.UndocumentedMentionAllowed`).
- App pages are named as the navigation names them in that language (the places and their sections in `PlaceRegistry`):
  "the **Startup** page", "the **Clean up** page", "die Seite **Apps von Windows**". The names of 1.x fail
  (`FormerPages` in `DocLintTests`). The lint reads every "the X page" and "die Seite X" (also der,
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
