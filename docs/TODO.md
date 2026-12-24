# Open items

What is still open. What needs real hardware or another Windows setup than the test VM is not ours to do: it is listed publicly in section 8 of [vm-test-plan.md](vm-test-plan.md).

## Releases

- **winget token:** `WINGET_CREATE_GITHUB_TOKEN` (classic, `public_repo` only) expires on 2027-12-17: renew it before the first release after that day.

## VM rows without a result

All in [vm-test-plan.md](vm-test-plan.md), where every row with an empty Result is open; this list is a selection of them, plus rows to run again. Each batch needs a few hours in PCO-Test.

- **Run first** (they delete files or test who may reach what; none has a result yet): "Cleanup", "Storage: Recycle", "Storage: refused", "Data folder", "Two Windows accounts", "OneDrive", "Reset detection" and "Desktop program uninstaller".
- **Can run now that newer releases are out:** the Update now step of "FAT32 and exFAT drives" (from 1.7.0 to the newest release) and the update step of "winget install and update" (winget has 1.7.0, 1.8.1 and 1.8.2).
- **Needs the owner** (from the batch of 2026-12-17):
  - "Health and Performance": on a PC with a graphics card (PresentMon sees no frames in PCO-Test), three A runs of a game, another program picked and the game again, Tunero and Windows restarted, then Delete all sets of this game. The rows "Benchmark: start with a key" and "Benchmark: a real comparison" belong to the same ten minutes.
  - The rows "What limits my game": they need a real game and a graphics card, and until they are done nobody has seen PresentMon end by its trace session, or measured what a recording costs a game.
  - "Remove apps" (optional): sign in once with a new local account; Microsoft News must be missing.
- **Run again after the fixes of 2026-12-17:** "Restore point check with System Protection on D: only", the PawnIO steps of "Health and Performance", and "Remove apps" with its app rows reached through UI Automation.
- **Waits for something:** the `--build-media` step of "One window under another name" needs an hour-long media build; "Hibernation value missing" and "Hibernation file size and type" need a PC or VM with hibernation (PCO-Test has none).
- **What the code alone cannot settle** (section 1): "Restore point frequency after a feature update" (a needless restore point question if the update removes the value while its backup stays).
- **Pages and features:** "Overview link to the recommended changes" (needs a PC with recommendations), "Laptop screen", "Text size" (elevated with a separate administrator account, a change of Windows' Text size while Tunero runs), "Set back to Windows default", the new steps of the Tools row, and the refusal of Save snapshot while the Startup list loads (it loads too fast in PCO-Test).
- **Previews:** `office.clipboardHistoryOn` stays undocumented and a preview until its row in the preview table passes. `security.deviceEncryptionPrevented` (No automatic device encryption, Expert) writes `PreventDeviceEncryption = 1` on a running system; the install media option that set the same value offline was removed because the PC still came out encrypted (section 7). Run its row in the preview table on a fresh install before encryption starts, and keep the preview mark until it passes.
- **Windows install media** (section 7): the rows marked "deferred to the VM batch phase", "Install apps at the first sign-in", "Remove unreviewed apps", "VM 1, first sign-in edge cases" and "Own ISO on a network share that drops". Builds with the download take 1 to 2 hours each; VM 4c (Resume, with the space refusal, a 20 s network drop during the download and the emptied boot mount after a hard restart) needs someone at the VM console.

## App and content

- **Windows defaults for the rest:** 187 tweaks offer Set back to Windows default (sourced, or measured in [windows-defaults.md](windows-defaults.md)). Of the rest, 42 change more than registry values (power plans, services, DNS, NVIDIA and adapter settings) and need a default per action kind first; 23 have a value that depends on the hardware, that setup or the first sign-in writes (file extensions, hidden files, dark mode), or that sits in the user's file classes, which the image does not hold, or whose value on a fresh Windows was not measured yet (`explorer.multiSelectMenu`, `input.layoutHotkeyOff`).
- **Startup Delete for the rest:** Active Setup components and the Explorer add-on lists `ShellServiceObjectDelayLoad`, `SharedTaskScheduler` and `Directory\Background\shellex\CopyHookHandlers` are listed only, because Microsoft documents no page for them. Delete for one of them needs its proof first (CONTRIBUTING, "Undocumented values": a VM test of the visible effect, or several independent sources).
- **Whole-app check:** the screenshot pass is done and its findings are fixed, except the capitals inside the lists of Startup and Scheduled tasks ("At sign-in, Publisher unknown"): German nouns keep theirs, so it needs strings of their own for the middle of a list. Speed against 1.7.18: the start is 3.6 s faster to idle; page opens measured at the same time after start are equal or faster (Release, 5 runs each). The perf report starts its interactions right after the preload, which comes earlier since 1.7.60, so its page times are comparable only between builds from 1.7.60 on.
- **P/Invokes:** move them to `LibraryImport` only in files that change anyway.

## Website dependencies

- **`css-select`:** an `overrides` entry in `website/package.json` forces 7.0.0, which brings `domutils` 4.1.2 (two high and four moderate advisories in 3.x, fixed in 4.1.0), because `svgo` 4.1.0 under `astro` asks for `^6.0.0`. Checked on 2026-12-23: svgo's selector plugins, the site's build and its tests pass with it. Build time only, nothing of it reaches the site. Remove the entry once svgo asks for 7.x itself.
- **`css-what`:** an `overrides` entry in `website/package.json` forces 8.1.0 (three moderate advisories in 7.x) because `svgo` 4.1.0 under `astro` asks for `^7.0.0`. Remove the entry once svgo and its `css-select` ask for 8.x themselves.
