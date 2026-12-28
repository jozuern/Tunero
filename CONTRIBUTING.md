# Contributing

Bug reports and ideas are welcome as issues, security problems as described in [SECURITY.md](SECURITY.md). For a code change, please open an issue first, so we can agree on the approach. Pull requests are accepted under the same license (GPL-3.0-only). Code from other projects needs a license compatible with it, and its notice.

## Build and run

You need Windows 11 x64 and the .NET SDK named in `global.json`.

```powershell
dotnet build                     # Debug: runs without administrator rights
dotnet test                      # all tests, also read-only checks of this PC
dotnet build -c Release && dotnet test -c Release --no-build --filter "Category!=Hardware"   # what CI runs
dotnet publish src/Optimizer.App -p:PublishProfile=SingleFile   # artifacts/publish/Tunero.exe
git config core.hooksPath .githooks   # once per clone: every commit raises the patch version
```

These switches help with a change to the window. They change nothing on the PC. `CommandLineVerbs.OtherSwitches` lists the others.

| Switch | Effect |
|---|---|
| `--screenshot <file.png>` | scans, writes a picture of the window and exits |
| `--page <name>` | the page for the picture (`Page` in the code) |
| `--select <id>` | opens a check or tweak in the details pane |
| `--lang en\|de`, `--theme Light\|Dark` | language and theme of this run |
| `--perf <file.txt>` | times the start and the pages |
| `--smoke <file.txt>` | goes through every page and dialog and writes what fails; CI runs it too |

## Layout

```
src/Optimizer.Core/   scan, checks, tweak engine, backups, and the catalog: Catalog/Tweaks and Data (JSON), Catalog/Docs (explanation pages)
src/Optimizer.App/    the window (WPF with WPF-UI) and the command line
tests/                xUnit; everything that changes something runs against a registry sandbox and fakes
website/              tunero.dev (Astro and Svelte), built from the catalog: npm ci, npm run dev, npm test, npm run build
```

## Rules

- **No test changes the real PC.** Use the sandbox and the fakes in `tests/Optimizer.Core.Tests/Fakes.cs`; `ArchitectureTests` stops real adapters. Try a real apply and undo in a virtual machine.
- **Stored files are a promise.** Undo has to work on every backup an earlier release wrote. Names of action types, properties, target keys, history records and check ids are never renamed or removed, only added. `BackupFormatTests` and `HistoryFormatTests` hold samples.
- **The app runs elevated:** never start or trust anything from a place a standard user can write to.
- **No telemetry, nothing resident.** New network use is started by the user and listed in `docs/PRIVACY.md`, in English and German.
- **English and German, always both.** No long dashes, bullets, middle dots or ellipsis characters in any text (a test checks this).
- **The window** uses WPF-UI and Windows 11 Fluent only, in light and dark mode.
- Changes a user notices go into `CHANGELOG.md`, in one or two lines.

## Adding a tweak

1. An entry in `Catalog/Tweaks/*.json`. The setting is documented by Microsoft or the hardware vendor, or follows [Undocumented values](#undocumented-values). Impact 0 to 5 only as far as the evidence goes: `measured` needs a cited measurement, everything else is `situational` or `disputed`. Risky and boot-critical tweaks are `"preview": true`.
2. A page in English and German under `Catalog/Docs/{en,de}/<id>.md`, with the headings of the existing ones, a summary of at most 200 characters and sources you opened yourself. The docs lint in the tests says what is missing.
3. `dotnet test` once with `PCO_UPDATE_DOCS=1`, then review the changed plans in `tests/Optimizer.Core.Tests/Fixtures/plans`. The counts in the README are checked against the catalog.

A new action type needs its own apply and undo test. A tweak left out on purpose goes into [docs/not-included.md](docs/not-included.md) and `Catalog/Data/notincluded.json`, so the search in the app explains it.

## Undocumented values

A value that Microsoft or the vendor does not document is allowed only when:

- it is harmless, fully reversible and below the risk `expert`;
- the tweak has `"undocumented": true`, and both pages say so;
- `"proof"` names a test that showed the visible effect, or several independent sources that show it working. Until then it stays `"preview": true`.

Risky ones stay out, such as NVIDIA Ultra Low Latency through driver values or forced Resizable BAR.

## New packages

A NuGet package that ships in the exe needs its license text in `src/Optimizer.App/Licenses/`, an entry in `licenses.json` there and a line in [docs/THIRD-PARTY-NOTICES.md](docs/THIRD-PARTY-NOTICES.md). After an update of a package, write the lock files again with `dotnet restore --force-evaluate`.
