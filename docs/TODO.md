# Open items

What is still open for the project. What needs real hardware or another Windows setup than the test VM is not ours to do: it is listed publicly in section 8 of [vm-test-plan.md](vm-test-plan.md).

## Release channels and the VM plan

- **winget:** the first version is in: pull request #450585 (`jozuern.Tunero` 1.6.0) was merged on 2026-12-14. 1.7.0 came out while it waited, so two steps are left (CONTRIBUTING, Releases step 4 and "The rename to Tunero" step 3): run the winget workflow by hand from the newest tag (`gh workflow run winget.yml --repo jozuern/Tunero --ref v1.7.0`), and once winget offers a current version drop "once the first version has passed review" from the README's install table and set `packages.winget.live` to true in `website/src/lib/repo.ts`. Chocolatey's moderators approve every version by hand (1.7.0 was pushed on 2026-12-09), and Scoop's bucket offers 1.7.0.
- **New VM plan rows** (section 1 of [vm-test-plan.md](vm-test-plan.md)): a failed start after a self-update and the code signing rows, which need a signed release newer than the installed one. 1.7.0 is one: run them with 1.6.0 in the VM, together with "Self-update of a downloaded copy".
- **Published screenshots:** the four pictures and `flow.gif` in the README (`docs/screenshots`) are from 1.4.35 and show the navigation and the Tweaks page as they were before the pages were regrouped; 1.7.0 came out with them. Render them again in the VM, dark mode.

## From the audit of 2026-10-30

- **VM checks** for findings the code alone cannot settle: whether `HibernateEnabled` can be missing while `powercfg /a` reports hibernation off (undo of `power.hibernateOff` reads a missing value as On); whether a feature update removes `SystemRestorePointCreationFrequency` while its backup stays (a needless restore point question within 24 hours); whether `RPSessionInterval` is set with System Protection on D: only (the restore point check is not specific to C:); whether a sign-out during a long `--apply` is now held like one in the window (fixed in code on 2026-10-31 and 2026-11-02: `OnSessionEnding` also waits for a command line run, and a hidden window names the reason with `ShutdownBlockReasonCreate`, without which Windows ends an app that has no visible window; see "Sign-out during a command line run" in vm-test-plan); whether the install media page stalls when the picked ISO lies on a network share that drops (fixed in code on 2026-11-02: the page looks at the ISO file only off the window's thread, once per read and when it is shown).

## From the audit of 2026-10-31

All 186 findings of the audit of 2026-10-31 and the follow-ups from the review of the merged fixes are done. What stays open:

- **Website build:** `deepmerge` 4.3.1 (prototype poisoning, low) comes only through `@sveltejs/vite-plugin-svelte`, which merges its defaults with our own config files at build time; nothing reaches the site, and no fixed version exists. The Dependabot alert is dismissed as a tolerable risk (2026-10-31); take the fixed version once one is out. `css-what` 7.0.0 (three moderate advisories that npm's audit lists, GHSA-4x64-245j-54h4, GHSA-2xp8-p559-r942 and GHSA-9j36-46c5-8qff, fixed in 8.1.0) is the same case: it comes only through `astro` and its `svgo` 4.1.0, which asks for `^7.0.0` and at most parses the selectors of our own SVG files at build time; no svgo release takes 8.x yet (checked 2026-12-15), and the fix npm offers is a downgrade of astro. Take it once svgo does.

## From the audit of 2026-11-02

All 229 findings are fixed in code. What only the VM can prove: the sign-out hold of a command line run (vm-test-plan section 1, "Sign-out during a command line run"), `office.clipboardHistoryOn`, which stays undocumented and a preview until its row in the preview table passes, and the Resume space refusal in VM 4c.

## From the audit of 2026-12-08

All 261 findings are fixed in code, one by keeping what it named (below); the large files of earlier audits are split into smaller ones by pure moves. What stays open:

- **VM rows without a result yet** ([vm-test-plan.md](vm-test-plan.md)): FAT32 and exFAT drives (export, export over an existing file, self-update), Unused program folders on PATH, Uninstall that ends early or hangs, the new steps of the Health, Tools, Scheduled tasks and Startup snapshot rows, and in VM 4c a 20 s network drop during the download and the emptied boot mount after a hard restart.
- **VM rows added after the audit:** Laptop screen (the navigation pane at 1920 x 1080 with 125 %) and Technical details (off on a first start).
- **Overview, from the verdict to Apply recommended:** the link under the readiness line is in, checked on this PC with sample lines only (no profile has recommendations here). Its row "Overview link to the recommended changes" waits for a PC with real ones.
- **Whole-key Delete on Startup** covers program exit monitors (`RegistryKeyAction`, SilentProcessExit); its VM row "Startup Delete for a program exit monitor" is open. The other places where one key is the entry are still listed only: Active Setup components (Microsoft documents no page for them, and Windows' own components would have to be told apart first), RunOnceEx sections and Explorer add-ons (the entry would have to carry its key).
- **Structure, in a session that works in the file anyway:** Remove apps gets a `ProgramsViewModel` of its own instead of sharing `AppsViewModel` with Install & update; one place in the app still builds a real adapter outside `AppServices` (the default process runner of `Launch` in `IShell.cs`: making it required touches every test that builds an update or uninstall service), and the nine view model tests that pass `null!` services use `AppFixture` (their classes then join the change gate collection, because the fixture resets the gate when it is disposed); P/Invokes move to `LibraryImport` only in files that change anyway; the constructor of `TweakItemViewModel` decides a row's switch, lock words and buttons in one scope of 158 lines: three small functions that return their values (a local function cannot set the get-only properties), with no change in behavior.

## Code structure and tests

From a review of the architecture (October 2026), with nothing of it left open. The window and the command line pick the profile and the plan with one function each (`ProfileCatalog.Choose`, `Recommendations.ForProfile`), `FirstSignInTests` compares both paths, `ExpectedPlanTests` keeps the plans of four sample PCs in `tests/Optimizer.Core.Tests/Fixtures/plans`, and the window's scan and plan state is a plain class (`ScanState`) that `ScanStateTests` runs without the window.

Looked at and left as is, so they need no second look: a startup policy class around `Program.Main` (every step there already calls its own tested class; what remains is their order, which is the policy), more interfaces around registry, services and tasks (`ActionContext` and `ArchitectureTests` cover them), versioned catalog metadata (the catalog ships inside the exe; the saved formats, backups and exports, carry versions already), more policy gates for risky changes (`IsBatchSafe`, enforced again in `TweakEngine`, edition and build conditions, `OsGate`, signed updates), a lint for vague wording (`DocLint` covers the typography; a phrase list would mostly flag good text), splitting `AdvisorChecks.cs` (22 small, independent check classes), automating the lock file and license step of NuGet Dependabot pull requests (it is the review that a new version brings its license), injecting `ChangeGate` and `Loc` instead of the singletons that serialize some App tests (seconds of test time), making Core members internal to catch unused public ones (large churn for a few findings), and Central Package Management (Dependabot groups the NuGet updates into one pull request, and they are made locally).

