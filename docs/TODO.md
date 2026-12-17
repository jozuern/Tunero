# Open items

What is still open for the project. What needs real hardware or another Windows setup than the test VM is not ours to do: it is listed publicly in section 8 of [vm-test-plan.md](vm-test-plan.md).

## Release channels and the VM plan

- **winget:** `jozuern.Tunero` has been in winget-pkgs since 2026-12-14; 1.7.0 was merged on 2026-12-17 (pull request #506635, after a moderator cleared winget's Defender race again) and `winget show jozuern.Tunero` finds 1.7.0. The token `WINGET_CREATE_GITHUB_TOKEN` expires on 2027-01-09: renew it before the release after that. Chocolatey approved 1.7.0 on 2026-12-09, and Scoop's bucket offers 1.7.0.
- **winget matches the Program Files copy:** since `jozuern.Tunero` is in winget, `winget list` takes the Installed apps entry of a copy installed into Program Files for that package (VM, 2026-12-16). With 1.7.0 in winget, `winget upgrade --all` offers it for a 1.6.0 copy installed that way, and Update all on Install & update runs `winget upgrade --all` without leaving Tunero out (its Chocolatey run passes `--except`): check in the VM what winget then does with the Program Files copy, and with a running winget copy, and leave `jozuern.Tunero` out of Update all if it installs a second copy.
- **New VM plan rows** (section 1 of [vm-test-plan.md](vm-test-plan.md)): a failed start after a self-update, "Self-update of a downloaded copy", "Installed copy updated and removed", "One window" and "One window under another name" need a signed release newer than the installed one: 1.7.0 is one, run them with 1.6.0 in the VM. "Code signature" runs with any signed release; Smart App Control is in section 8.
- **Other open VM rows** ([vm-test-plan.md](vm-test-plan.md)): "Remove apps" (gone for a new user too, back from the Store link), "VM 1, first sign-in edge cases" and the Text size row (below, persona review). Each needs a few hours in PCO-Test; start them as one batch.
- **No automatic device encryption** (`security.deviceEncryptionPrevented`, Expert, preview): it writes `PreventDeviceEncryption = 1`, the value whose install media option was removed on 2026-12-17, because media built with it still came out encrypted (section 7 of the VM plan). That test set the value offline before setup; the tweak sets it on a running system, which is a different case. Run its row (102) on a fresh install before encryption starts, and keep the preview mark until it passes. Add to both pages that Microsoft's OEM guide treats turning off device encryption as a licensing matter for PC makers (open the page first and cite only what it says).
- **Install media VM batch** (section 7 of [vm-test-plan.md](vm-test-plan.md), rows marked "deferred to the VM batch phase", and "Install apps at the first sign-in" and "Remove unreviewed apps"): builds with the download take 1 to 2 hours each on this line; Resume (VM 4c) needs the page, so someone at the VM console.

## From the audit of 2026-10-30

- **VM checks** for findings the code alone cannot settle (rows "Hibernation value missing", "Restore point frequency after a feature update", "Restore point check with System Protection on D: only", "Sign-out during a command line run" and "Own ISO on a network share that drops" in vm-test-plan): whether `HibernateEnabled` can be missing while `powercfg /a` reports hibernation off (undo of `power.hibernateOff` reads a missing value as On); whether a feature update removes `SystemRestorePointCreationFrequency` while its backup stays (a needless restore point question within 24 hours); whether `RPSessionInterval` is set with System Protection on D: only (the restore point check is not specific to C:); whether a sign-out during a long `--apply` is now held like one in the window (fixed in code on 2026-10-31 and 2026-11-02: `OnSessionEnding` also waits for a command line run, and a hidden window names the reason with `ShutdownBlockReasonCreate`, without which Windows ends an app that has no visible window; see "Sign-out during a command line run" in vm-test-plan); whether the install media page stalls when the picked ISO lies on a network share that drops (fixed in code on 2026-11-02: the page looks at the ISO file only off the window's thread, once per read and when it is shown).

## From the audit of 2026-10-31

All 186 findings of the audit of 2026-10-31 and the follow-ups from the review of the merged fixes are done. What stays open:

- **Website build:** `deepmerge` 4.3.1 (prototype poisoning, low) comes only through `@sveltejs/vite-plugin-svelte`, which merges its defaults with our own config files at build time; nothing reaches the site, and no fixed version exists. The Dependabot alert is dismissed as a tolerable risk (2026-10-31); take the fixed version once one is out. `css-what` (three moderate advisories, GHSA-4x64-245j-54h4, GHSA-2xp8-p559-r942 and GHSA-9j36-46c5-8qff, fixed in 8.1.0) comes only through `astro` and its `svgo` 4.1.0, which asks for `^7.0.0`: an `overrides` entry in `website/package.json` forces 8.1.0 since 2026-12-15 (the built site is the same file for file, and svgo still inlines styles with it). Remove the entry once svgo and its `css-select` ask for 8.x themselves.

## From the audit of 2026-11-02

All 229 findings are fixed in code. What only the VM can prove: the sign-out hold of a command line run (vm-test-plan section 1, "Sign-out during a command line run"), `office.clipboardHistoryOn`, which stays undocumented and a preview until its row in the preview table passes, and the Resume space refusal in VM 4c.

## From the audit of 2026-12-08

All 261 findings are fixed in code, one by keeping what it named (below); the large files of earlier audits are split into smaller ones by pure moves. What stays open:

- **VM rows without a result yet** ([vm-test-plan.md](vm-test-plan.md)): FAT32 and exFAT drives (export, export over an existing file, self-update), Unused program folders on PATH, Uninstall that ends early or hangs, the new steps of the Health, Tools, Scheduled tasks and Startup snapshot rows, and in VM 4c a 20 s network drop during the download and the emptied boot mount after a hard restart.
- **VM rows added after the audit:** Laptop screen (the navigation pane at 1920 x 1080 with 125 %) and Technical details (off on a first start).
- **Overview, from the verdict to Apply recommended:** the link under the readiness line is in, checked on this PC with sample lines only (no profile has recommendations here). Its row "Overview link to the recommended changes" waits for a PC with real ones.
- **Whole-key Delete on Startup** covers program exit monitors (`RegistryKeyAction`, SilentProcessExit) and the icon overlay and copy hook handlers of other programs; a RunOnceEx command is deleted as a single value. The VM rows "Startup Delete for a program exit monitor" and "Startup Delete for RunOnceEx and Explorer handlers" are open. Still listed only, because Microsoft documents no page for them: Active Setup components, and the Explorer add-on lists `ShellServiceObjectDelayLoad`, `SharedTaskScheduler` and `Directory\Background\shellex\CopyHookHandlers`. They follow CONTRIBUTING, "Undocumented values": Delete for one of them needs its proof first (a VM test of the visible effect, or several independent sources).
- **Structure, in a session that works in the file anyway:** P/Invokes move to `LibraryImport` only in files that change anyway.

## From the persona review of 2026-12-17

Six user personas (an office user, a reader with low vision, a competitive gamer, an administrator and two more) went through the app; most of what they found is in (1.7.19 to 1.7.43). What stays open:

- **Back to the Windows default:** a row shown as "Already set" (set by Windows, a policy or another tool) has no way back to the stock value; the details pane only shows the value. A button "Set back to Windows default" with the normal confirmation and a backup needs the Windows default of each action in the catalog, with a source for each: deleting the value is not the default for many settings (`NetworkThrottlingIndex` exists on a fresh install). Add the defaults first, then the button for the actions that have one.
- **Failed install media build:** the failure line names the stage, the error code and the log, but not what is left: whether the download is kept, whether the work files were deleted, whether Build ISO starts over. Add one sentence from what the build really kept at that stage (a stopped build already says the ISO file was not changed). Left while another session reworked the install media code.
- **Short windows:** at 1280 x 720 the fixed head of Tweaks and Startup (title, intro, filter card) leaves room for two or three rows, about one and a half with the details pane open. Below about 800 px of height, let title, intro and filters scroll with the list and keep only the search box in place, or fold the intro and the legend line.
- **Not rendered yet:** the new VM row "Text size" (elevated with a separate administrator account, a change of Windows' Text size while Tunero runs) has no result yet.
- **Whole-app check:** a full screenshot pass (`all-shots`) and a speed comparison against 1.7.18 over all changes of the review.

## README

- **Structure:** the README is long and hard to scan. Give it a clear order (what Tunero is, download, screenshots, what it does, trust, questions, building), shorter sections and less detail in the top half; move what only contributors need to CONTRIBUTING and keep the facts the tests and the website read from it (the counts) in place.

## Code structure and tests

From a review of the architecture (October 2026), with nothing of it left open. The window and the command line pick the profile and the plan with one function each (`ProfileCatalog.Choose`, `Recommendations.ForProfile`), `FirstSignInTests` compares both paths, `ExpectedPlanTests` keeps the plans of four sample PCs in `tests/Optimizer.Core.Tests/Fixtures/plans`, and the window's scan and plan state is a plain class (`ScanState`) that `ScanStateTests` runs without the window.

Looked at and left as is, so they need no second look: a startup policy class around `Program.Main` (every step there already calls its own tested class; what remains is their order, which is the policy), more interfaces around registry, services and tasks (`ActionContext` and `ArchitectureTests` cover them), versioned catalog metadata (the catalog ships inside the exe; the saved formats, backups and exports, carry versions already), more policy gates for risky changes (`IsBatchSafe`, enforced again in `TweakEngine`, edition and build conditions, `OsGate`, signed updates), a lint for vague wording (`DocLint` covers the typography; a phrase list would mostly flag good text), splitting `AdvisorChecks.cs` (22 small, independent check classes), automating the lock file and license step of NuGet Dependabot pull requests (it is the review that a new version brings its license), injecting `ChangeGate` and `Loc` instead of the singletons that serialize some App tests (seconds of test time), making Core members internal to catch unused public ones (large churn for a few findings), and Central Package Management (Dependabot groups the NuGet updates into one pull request, and they are made locally).

