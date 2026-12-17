# Open items

What is still open. What needs real hardware or another Windows setup than the test VM is not ours to do: it is listed publicly in section 8 of [vm-test-plan.md](vm-test-plan.md).

## Releases

- **winget token:** `WINGET_CREATE_GITHUB_TOKEN` expires on 2027-01-09: renew it before the first release after that day.
- **winget and a running winget copy:** winget never installs a second copy over a setup-installed Tunero: Update all's machine command skips it with "different install technology" (VM, 2026-12-17). But when Tunero itself is a winget copy, it runs while Update all's user command does, so that command always fails on Tunero with "remove: Access is denied" (0x8a150003) in the winget window. Leave `jozuern.Tunero` out of that run, or say in the app that Update now updates Tunero.

## VM rows without a result

All in [vm-test-plan.md](vm-test-plan.md). Each batch needs a few hours in PCO-Test.

- **Needs the owner** (from the batch of 2026-12-17):
  - "Sign-out during a command line run": sign out in PCO-Test while an `--apply` of sections 3 and 4 runs, check Windows' wait screen, Cancel, sign out again once it ends, then `--undo-all`.
  - "Health": on a PC with a graphics card (PresentMon sees no frames in PCO-Test), three A runs of a game, another program picked and the game again, Tunero and Windows restarted, then Clear.
  - "Startup Delete for RunOnceEx and Explorer handlers": sign out and in with a real shell handler deleted.
  - "Remove apps" (optional): sign in once with a new local account; Microsoft News must be missing.
  - PawnIO: after the next restart of PCO-Test, `HKLM\SYSTEM\CurrentControlSet\Services\PawnIO` is gone.
- **Run again after the fixes of 2026-12-17:** "Restore point check with System Protection on D: only", the PawnIO steps of "Health", and "Remove apps" with its app rows reached through UI Automation.
- **Waits for something:** the Update now step of "FAT32 and exFAT drives" needs 1.7.0 updating to 1.8.0; the `--build-media` step of "One window under another name" needs an hour-long media build; "Hibernation value missing" needs a PC or VM with hibernation (PCO-Test has none).
- **What the code alone cannot settle** (section 1): "Restore point frequency after a feature update" (a needless restore point question if the update removes the value while its backup stays).
- **Pages and features:** "Overview link to the recommended changes" (needs a PC with recommendations), "Laptop screen", "Text size" (elevated with a separate administrator account, a change of Windows' Text size while Tunero runs), "Set back to Windows default", the new steps of the Tools row, and the refusal of Save snapshot while the Startup list loads (it loads too fast in PCO-Test).
- **Previews:** `office.clipboardHistoryOn` stays undocumented and a preview until its row in the preview table passes. `security.deviceEncryptionPrevented` (No automatic device encryption, Expert) writes `PreventDeviceEncryption = 1` on a running system; the install media option that set the same value offline was removed because the PC still came out encrypted (section 7). Run its row in the preview table on a fresh install before encryption starts, and keep the preview mark until it passes.
- **Windows install media** (section 7): the rows marked "deferred to the VM batch phase", "Install apps at the first sign-in", "Remove unreviewed apps", "VM 1, first sign-in edge cases" and "Own ISO on a network share that drops". Builds with the download take 1 to 2 hours each; VM 4c (Resume, with the space refusal, a 20 s network drop during the download and the emptied boot mount after a hard restart) needs someone at the VM console.

## App and content

- **Windows defaults for the rest:** 173 tweaks offer Set back to Windows default (sourced, or measured in [windows-defaults.md](windows-defaults.md)). Of the rest, 42 change more than registry values (power plans, services, DNS, NVIDIA and adapter settings) and need a default per action kind first; 21 have a value that depends on the hardware, that setup or the first sign-in writes (file extensions, hidden files, dark mode), or that sits in the user's file classes, which the image does not hold.
- **Startup Delete for the rest:** Active Setup components and the Explorer add-on lists `ShellServiceObjectDelayLoad`, `SharedTaskScheduler` and `Directory\Background\shellex\CopyHookHandlers` are listed only, because Microsoft documents no page for them. Delete for one of them needs its proof first (CONTRIBUTING, "Undocumented values": a VM test of the visible effect, or several independent sources).
- **Whole-app check:** the screenshot pass is done and its findings are fixed, except the capitals inside the lists of Startup and Scheduled tasks ("At sign-in, No publisher"): German nouns keep theirs, so it needs strings of their own for the middle of a list. Speed against 1.7.18: the start is 3.6 s faster to idle; page opens measured at the same time after start are equal or faster (Release, 5 runs each). The perf report starts its interactions right after the preload, which comes earlier since 1.7.60, so its page times are comparable only between builds from 1.7.60 on.
- **P/Invokes:** move them to `LibraryImport` only in files that change anyway.

## Website dependencies

- **`deepmerge` 4.3.1** (prototype poisoning, low) comes only through `@sveltejs/vite-plugin-svelte`, which merges its defaults with our config files at build time; nothing reaches the site, and no fixed version exists. The Dependabot alert is dismissed as a tolerable risk; take the fixed version once one is out.
- **`css-what`:** an `overrides` entry in `website/package.json` forces 8.1.0 (three moderate advisories in 7.x) because `svgo` 4.1.0 under `astro` asks for `^7.0.0`. Remove the entry once svgo and its `css-select` ask for 8.x themselves.
