<p align="center"><img src="docs/brand/tunero-icon-256.png" width="96" alt="Tunero icon"></p>

# Tunero

**Built to be the only PC optimizer you need on Windows 11.**

Tunero finds what really costs your games frame rate, fixes what it can and tells you how to fix the rest. It brings the useful settings of the popular tweak tools, debloat scripts and system utilities into one app (privacy, debloat, cleanup, startup, services, Windows Update) and tells you which popular tweaks are placebo. Every finding and every change comes with an explanation and sources, and every setting it changes is backed up first and can be undone. Gaming first, with profiles for laptops, battery, office, quiet and older PCs. One exe for Windows 11 25H2 or newer (x64), in English and German.

**Website: [tunero.dev](https://tunero.dev)**, in English and German: a demo PC to try the scan and the fixes on, how every tweak rates for games, and a page for [every tweak](https://tunero.dev/tweaks/) and [every check](https://tunero.dev/checks/) with its sources.

<p align="center"><img src="docs/screenshots/flow.gif" width="800" alt="The Overview after a scan, the confirmation of the recommended changes, the progress while a restore point is created, the result, the Changes page, and Undo all with the exact values"></p>

## Download

Get `Tunero.exe` from [tunero.dev](https://tunero.dev) or the [Releases](https://github.com/jozuern/Tunero/releases) page, or install it with a package manager:

| | Install | Start |
|---|---|---|
| winget | `winget install jozuern.Tunero` | `tunero` |
| Chocolatey | `choco install tunero` | `tunero` |
| Scoop | `scoop bucket add tunero https://github.com/jozuern/scoop-bucket`, then `scoop install tunero/tunero` | Start menu, Scoop Apps |

The exe asks for administrator rights because it changes system settings. Releases are code signed by "Open Source Developer Joshua Zürn"; Windows SmartScreen may still warn on the first start of a new release until enough people have run it: "More info", then "Run anyway". On the first start a signed release shows the result of its scan and, on the Overview, offers to install itself in `C:\Program Files\Tunero` with a Start menu entry and an entry under Installed apps; "Use without installing" keeps the exe where it is. A copy on a USB stick or a network drive is never moved or deleted by the installation. A copy from a package manager is updated by it: "Update now" in the app runs `winget upgrade`, `choco upgrade` or `scoop update`. winget and Chocolatey review every new version first, which can take a few days; the Scoop bucket has a release within a few hours. How to check a download: [Code signing](#code-signing).

## Screenshots

<p align="center"><img src="docs/screenshots/overview-en-dark.png" width="800" alt="The Overview in the simple view: the result of the scan in one sentence with a button to improve 3 settings, a list of what is left to do, and tiles for what bothers you, such as Games stutter or The drive is full"></p>

<p align="center"><img src="docs/screenshots/tweaks-en-dark.png" width="800" alt="Windows tweaks in the simple view: four sets, such as Better for games and Less advertising, and the settings of the chosen one, each with a switch and a line on what you will notice"></p>

<p align="center"><img src="docs/screenshots/system-info-en-dark.png" width="800" alt="This PC in the full view, section Hardware: whether the parts run as they should, tiles for processor, memory, display, mainboard and Windows, and the details below"></p>

<p align="center"><img src="docs/screenshots/search-en-dark.png" width="800" alt="Search for defender: the reason why turning off Defender is not offered comes first, then what the app offers for Defender"></p>

## What it does

**For everyday use**

- **Scan and fix:** 67 read-only checks find real problems (a monitor at 60 Hz, memory without XMP, the wrong power plan, a game library on a hard disk, Windows waiting for a restart) and say what to do about the ones Tunero cannot change itself, in Windows, in the BIOS or on the hardware, plus game access per anti-cheat. A check that cannot read something says so and gives no advice. A result you keep on purpose can be ignored.
- **What to do now:** after the scan, the Overview says in one sentence whether something needs you and what Tunero can improve. Under it stands one list, the most important first: the steps you do yourself, each with what is behind it and a guide that says how long it takes and whether it costs money, and the settings Tunero can improve for you, as one row that opens to a list you can untick. One window lists every change before it is made, each with a tick you can take away, shows how far it is, and ends with what changed and an Undo per change. Risky, boot-critical, anti-cheat sensitive, Preview and not fully reversible items are never included.
- **Profiles:** Gaming, Laptop gaming, Battery, Office, Quiet and cool, Older PC. The first start asks once what this PC is for, and "Change" on the Overview asks again. A profile changes nothing by itself; it decides what is recommended and which impact is shown.
- **Fix a problem:** pick what you notice (stutter, a slow start, no sound, no internet) and get a list for this PC: what to try first for free, what Tunero can change, where to measure, and what costs money. It does not claim to know the cause. Repairs say how long they take and what they do to open programs.
- **Undo:** every change is backed up first (plus a restore point once per session), verified after applying and listed on the Changes page with Undo, also after a restart. Changes that are no longer in place, because a Windows update reset them or you or another program changed them back, are listed: you tick the ones to apply again, and Tunero leaves the others as they are.
- **Remove apps and clean up:** a reviewed list of 130 removable apps, desktop programs with their own uninstaller (with a check for the folders and shortcuts they left behind), OneDrive and Microsoft Edge where Windows allows removing it, and 13 cleanup categories that never follow links, with what each one brings and a goal for the free space (Windows itself removes a previous installation in Windows.old).
- **Windows Update without surprises** (Pro and higher, documented policies): no update restarts in the evening, restarts when you choose for up to a week, monthly updates one week later.
- **Search:** Ctrl+F searches the whole app: tweaks, checks, tools, settings, services, startup entries and apps. Looking for a popular tweak the app leaves out shows why.

**For power users**

- **260 catalog tweaks** with gaming impact from 0 to 5, a mark where the evidence is disputed, risk and sources, in a table that sorts by every column, with filters by state, impact and property and check boxes to change several at once (the simple view has four sets instead, such as "More privacy", in everyday words), plus tweaks built for this PC: per-game NVIDIA profiles, MSI mode per device and interrupt affinity for the graphics card (risky), startup entries, services, Windows features.
- **Setups:** save tweaks as a group under a name, such as one for work and one for playing, and switch between the groups in the list, on their own page or with `--setup`. A switch turns on what is in the group and takes back what the one before turned on, after one question that lists both. Two suggestions, Play and Everyday, are there from the start.
- **Exact changes:** the confirmation lists every registry value, service, task or setting with its current and new value; blocked changes say why.
- **Privacy, browsers and Windows:** documented policies for Microsoft Edge, Google Chrome and Brave, Windows AI features (Recall, Paint, Notepad), app permissions, notifications, the taskbar and Start, and security options such as LSA protection and Defender network protection.
- **Games and DNS:** whether this PC meets what Vanguard, FACEIT, Easy Anti-Cheat, BattlEye and EA Javelin ask for, a guided test that measures a game before and after a change and says how sure the difference is, a row per installed game with its drive, graphics card, anti-cheat readiness, NVIDIA profile and last measurement, games of no launcher added by hand, NVIDIA driver settings through the documented driver settings interface (NVAPI), a DNS server choice for IPv4 and IPv6 and an opt-in DNS benchmark.
- **Startup and services:** the programs that start with Windows, scheduled tasks, services, drivers and the other places programs hook into (as in Autoruns). Each is a table that sorts by every column, with filters (running, automatic, other vendors, not signed, turned off) and check boxes to turn several off or set their start type with one confirmation. With signature checks, VirusTotal lookups (your own key), snapshots to compare, a CSV export and Delete for the common places (backed up, undone on the Changes page). Windows' own services and tasks can be changed too once you allow risky changes; what is needed to run, protect or update Windows stays locked and says why.
- **Install and update:** common apps with winget or a search of winget, updates one at a time or all at once (also Chocolatey and Scoop, and it says whether the Microsoft Store has updates), the update commands of developer tools, and how old the drivers are.
- **Storage:** reads a drive only when you select Analyze, straight from the NTFS file table, and shows a folder tree beside a treemap, the space by file type, the largest files, duplicate files and what grew since an earlier analysis of the same drive. What you delete goes to the Recycle Bin; Windows, program and cloud folders are never offered.
- **Tools and health:** Windows features, program start priorities, screen, sleep and power button settings, every setting of the active power plan (also the ones Windows hides) with its Windows default and an undo of its own, a check that says where your connection breaks, network fixes, Windows Update repair, SFC and DISM, quick fixes, a recording while you play that says what limited the game and what its stutter came together with, a frame rate benchmark with PresentMon that keeps its runs per game, a throttle check, a measurement of how long drivers hold up the processor, opt-in live readings, and a This PC page with the faults, updates and driver installs of the last 30 days, day by day, what Windows reports about its protection, and the condition of drives and battery.
- **Reinstall Windows:** builds a Windows 11 ISO from Microsoft's newest download or your own ISO, without the preinstalled apps you tick and the account and setup questions, optionally for PCs Windows 11 does not support, and with Tunero on it: at the first sign-in it applies your profile's recommendations and installs the apps you ticked. A Gaming preset sets the apps and the profile in one step. Downloads are checked against Microsoft's signed catalog, and a failed build cleans up or can be resumed.
- **New accounts:** copy the per-user tweaks you applied to the Default profile, so accounts created later start with them.
- **Export, Import and command line:** move your changes to another PC or a fresh install, in the app or with `--apply` ([Command line](#command-line)).
- **System info:** whether memory, graphics card, SSDs, monitors and network run as fast as they can, for a slow PC whether an upgrade is enough, and everything the scan read, from processor and memory modules to displays, drives and firmware security, with a button that copies it all for a forum post or a bug report.
- **Keyboard:** Ctrl+F search, F5 reads the page again or scans again, F6 goes round the parts of the window (search, navigation, page, details, result), Ctrl+Down and Ctrl+Up go from section to section, also in an explanation, Esc closes the details. An explanation can be read line by line and copied.

## Why you can trust it

- **It shows its work.** Every check and every change has a page with what it does, why, how solid the evidence is and the sources, in English and German.
- **Every setting it changes can be undone.** Each change is backed up first and can be undone on the Changes page, also after a restart or an update of the app; Uninstall offers to undo everything before it removes the app. Removed apps, deleted files and data Windows deletes when a setting turns off (such as Recall snapshots) are the exception, and the app says so before. [What happened in a test when everything was undone](https://tunero.dev/undo-test/).
- **No placebo sold as a boost.** Popular tweaks that do nothing or cost more than they bring are left out, and the search says why when you look for one. The full list with sources is on [tunero.dev](https://tunero.dev/left-out/) and in [docs/not-included.md](docs/not-included.md). Nine popular ones are still there for those who look for them, although we found no reliable measurement that shows they help: they are marked Disputed and rated 0 for games.
- **Documented settings.** The app uses settings that Microsoft or the hardware vendor documents. About one in four tweaks use a value Microsoft does not document (the value behind a Windows Settings switch, or a widely used one such as the classic right-click menu). Every such value is harmless and can be set back completely: these tweaks carry a "Value not documented" badge, their page says so, and they stay previews until a test has shown that the value works.
- **Security stays on.** It never recommends turning off security features that anti-cheats require, and keeps changes that turn off security features or touch the boot configuration behind "Allow risky changes".
- **It looks at your PC first.** It recommends only what fits this PC and your profile.
- **Nothing runs in the background.** No service, no tray icon, no telemetry. Windows applies the settings itself; the app runs only when you start it, or once after you sign in if you turn on "Apply my changes again when Windows resets them" in Settings (a scheduled task).

### How it is tested

The tests apply and undo every catalog tweak made of registry values against a registry sandbox, restore a saved backup of every kind of change the way an earlier version wrote it, and run the other changes against fake system interfaces; parts of the [VM test plan](docs/vm-test-plan.md) are run by hand in a Hyper-V virtual machine with Windows 11 26H2 Pro (Home and 25H2 are supported but have been tested less). A row there with an empty result has not been run yet. A few parts need hardware a virtual machine does not have (NVIDIA driver settings, network adapter properties, laptop and battery checks, AMD-specific checks) or another Windows setup; [what is not tested](docs/vm-test-plan.md#8-not-tested-in-the-test-vm) is listed. Tweaks that are not proven yet carry a **Preview** tag and are never part of the Overview's checklist. Create a restore point or a backup before you change anything; the app creates one before its first change if System Protection is on.

### Privacy

No telemetry, no accounts. At start the app asks GitHub whether a new version exists; you can turn that off in Settings. Otherwise it goes online only for features you start or turn on, such as a VirusTotal lookup, the connection check, the DNS benchmark, app installs and updates, the Windows download for install media and the repairs and Windows features on Tools. After an unexpected error it asks whether to open a GitHub bug report filled in with the error details, without your user or computer name; nothing is sent unless you submit it there. Details: [docs/PRIVACY.md](docs/PRIVACY.md).

### Code signing

Releases from 1.2.3 on are signed with a [Certum](https://www.certum.eu/) code signing certificate for open source developers, issued to Joshua Zürn; Windows shows the publisher as "Open Source Developer Joshua Zürn". Every signature carries a timestamp from Certum, so it stays valid after the certificate (renewed every year) expires.

To check a download: right-click the exe, Properties > Digital Signatures, or `Get-AuthenticodeSignature Tunero.exe` in PowerShell, and compare its SHA-256 with the `.sha256` file of the release (`Get-FileHash Tunero.exe`). Releases after 1.0.0 carry a build provenance attestation: `gh attestation verify Tunero.exe --repo jozuern/Tunero` shows that GitHub's release workflow released the exe from the tagged commit of this repository (for a signed release: the workflow's own build plus the signature). A published release cannot be changed afterwards (GitHub's immutable releases), and the in-app update checks the release signature (`Tunero.exe.sig`) and installs nothing without a valid one. Releases up to 1.2.0 are not code signed: for those, the SHA-256 file and the release signature are how to check a download.

A signature tells you who published the exe and that it was not changed since. It does not make every warning go away: SmartScreen also waits until a file or its signing certificate has enough reputation, so a signed release can still show "Windows protected your PC" at first ("More info" then names the publisher). Smart App Control lets apps with a valid signature from a certificate authority in Microsoft's Trusted Root Program run, unless Microsoft rates them unsafe; it blocks the unsigned releases up to 1.2.0.

The policy for signed releases:

- **Who is involved:** the project has one member, [Joshua Zürn](https://github.com/jozuern), who is committer, reviewer and approver. Changes from anyone else (pull requests) are reviewed by him before they are merged. He signs each release himself.
- **What gets signed:** only `Tunero.exe` as built by the [release workflow](.github/workflows/release.yml) on GitHub's runners from a version tag on `main`. The key stays in Certum's cloud (SimplySign) and signs only after a login with a one-time code from his phone. The signing script ([scripts/sign-release.ps1](scripts/sign-release.ps1)) checks the build's provenance attestation before it signs, and the release workflow publishes the signed exe only when it differs from that build by nothing but the signature ([scripts/check-signed-build.ps1](scripts/check-signed-build.ps1)). Nothing built elsewhere and no third-party program is signed.
- **Accounts:** the GitHub account uses multi-factor authentication, and every SimplySign login needs a one-time code from the phone.
- **Privacy:** Apart from the check for a new version at start, which you can turn off in Settings, this program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it. The features that go online when you start or turn them on are listed in [docs/PRIVACY.md](docs/PRIVACY.md).

### What it does not replace

Tunero is built to be the only PC optimizer you need, and it says plainly where it is not:

- **Driver removal and custom driver packages:** a clean graphics driver removal stays with Display Driver Uninstaller (DDU) and custom NVIDIA packages with NVCleanstall; the Drivers card explains DDU and links to it, and Updates and new apps lists both.
- **Live per-process rules:** Process Lasso adjusts running programs all the time, which needs a program in the background. Tunero runs only when you start it, so it offers start priorities that Windows applies by itself instead.
- **Security trade-offs:** tweaks that turn off Defender, UAC or updates for a few frames stay out ([docs/not-included.md](docs/not-included.md) lists them with sources). One risky tweak turns off virtualization-based security and memory integrity; it is never recommended and says what it costs. Tools such as AtlasOS go further than Tunero on purpose.
- **Writing USB drives and changing Setup further:** Tunero builds the ISO; a tool such as Rufus writes it to a USB drive. Disk layouts, drivers in the image and other Setup changes (Flyoobe, NTLite) stay with those tools.

## Questions

**Was this called PCOptimizer?** Yes, up to version 0.7.3. Links to the old repository address keep working, and the data folder with your backups moves to the new name on the first start. The in-app update of those versions finds a newer release but cannot install it: download `Tunero.exe` once by hand.

**Why is tweak X not included?** Many popular tweaks do nothing on Windows 11, use settings nobody documents, or cost more than they bring. Search for it in the app (Ctrl+F) to see the reason; [docs/not-included.md](docs/not-included.md) lists them all with sources, including the ones earlier versions offered.

**What does the "Preview" tag mean?** It marks tweaks that are risky or whose effect is not proven on real Windows yet: every change marked "Risky" or boot-critical, undocumented values without proof, and settings not yet tested on real hardware (such as the NVIDIA driver settings). The Overview's checklist never includes it. Apply it on its own, after a restore point, and check the result.

**Will it make my games faster?** Often, when the scan finds a real problem: a monitor left at 60 Hz, memory without XMP or a processor held at its base clock holds games back, and the app fixes that or tells you how. Most catalog tweaks are about privacy, the browser and Windows settings and rate 0 for games; the ones that can matter are rated per PC. Where we have no measurement, the number is our own estimate, and each page says what is known. The benchmark on the Measure page lets you measure your own games.

**Can I undo everything?** Every change the app makes is backed up and can be undone on the Changes page, also after a restart or an update of the app. Removing an inbox app cannot be undone by the app; the Store link stays where the Store still offers it.

**Does it work on Windows 11 Home?** Yes. Some Group Policy based tweaks only work on Pro, Enterprise or Education; the app does not offer them on Home. Home has been tested less than Pro so far.

**Can I use it on a work PC?** Ask your administrator first. Tunero recognizes a PC that belongs to a domain, Entra ID or an MDM service and says so on the Overview. A policy your organization has set stays as it is, whichever way you apply a change, and your organization's policies can overwrite what you change.

**Which Windows versions?** Windows 11 25H2 and newer on x64. Home and Pro 24H2 get no updates since 13 October 2026: on 24H2 the app still starts, with a note, so changes made there can be undone, but update Windows before you make new ones. Builds newer than the ones it was tested on run with a "not validated" note.

**Why does it need administrator rights?** Most settings it changes are machine-wide. Its data folder (`%ProgramData%\Tunero`) is locked to administrators, and links or files planted there by other accounts are removed before use.

**How do I uninstall it?** Settings > Uninstall removes Tunero from this PC. When changes of the app are still active, it offers to undo them first; if one cannot be undone, it removes nothing. It also says when backups of other Windows accounts go with it: only those accounts can undo their changes, before the uninstall. While another Tunero runs on the PC, it asks you to close that one first. Then the app closes, and a moment later its exe, its data folder `%ProgramData%\Tunero` (backups, logs, settings) and its Start menu entry are gone, and for a copy installed in Program Files also that folder and its entry under Installed apps (Windows' Uninstall button there does the same). A copy installed with winget, Chocolatey or Scoop is removed by that package manager (`winget uninstall jozuern.Tunero`, `choco uninstall tunero`, `scoop uninstall tunero`), so its list stays right; uninstalling with the package manager alone keeps the data folder and its backups. `choco uninstall` also removes the task of "Apply my changes again" in Settings; before `winget uninstall`, turn that off in Settings.

What stays: restore points, apps you installed through Tunero and the PawnIO sensor driver. Remove those apps and PawnIO in Windows under Settings > Apps > Installed apps if you no longer need them; if the PawnIO driver stays in Windows after that, find the oem file with the original name pawnio.inf in `pnputil /enum-drivers` and run `pnputil /delete-driver <file> /uninstall`. To remove Tunero by hand: undo your changes on the Changes page, then delete the exe, the folder `%ProgramData%\Tunero` and `Tunero PC Optimizer` in the Start menu folder (`%AppData%\Microsoft\Windows\Start Menu\Programs`); for an installed copy also `C:\Program Files\Tunero` and the registry key `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Tunero`.

## Command line

For a fresh install or several PCs, export your changes (on the Changes page or with `--export`) and apply the file without the window, or apply the recommended list of a profile:

```powershell
Start-Process Tunero.exe -ArgumentList '--apply', 'C:\Temp\my-changes.tunero.json', '--log', 'C:\Temp\apply.txt' -Verb RunAs -Wait
Start-Process Tunero.exe -ArgumentList '--apply-recommended', '--profile', 'gaming', '--log', 'C:\Temp\recommended.txt' -Verb RunAs -Wait
```

Or name single changes, with a number of your own where one is possible, or a setup:

```powershell
.\Tunero.exe --list | Out-Host
.\Tunero.exe --set 'explorer.fileExtensions,updates.qualityUpdatesWeekLater=14' | Out-Host
.\Tunero.exe --setup 'Play' | Out-Host
```

A run prints its result in the terminal it was started from, which has to run as administrator for that. Tunero is a window program, so the terminal does not wait for it by itself: `| Out-Host` (in cmd `start /wait`) makes it wait. Ctrl+C or a closed terminal does not cut a change off halfway.

Give full paths: a run started as administrator may not begin in your folder. With `--log` the result is also in a file. An elevated run never overwrites a file, so use a new name for each run: when the file exists or cannot be created, nothing is done (exit code 13).

| Switch | Effect |
|---|---|
| `--apply <file>` | Applies an exported changes file with the rules of Import: Preview, risky and anti-cheat sensitive changes and power plan settings with a consequence you should know (such as no password after sleep) are listed in the log, not applied (see `--allow`), a change that a policy of your organization holds is left out and named, and apps to install are only named. A usage profile in the file is saved. |
| `--plan <file>` | Says what `--apply` would do with this file and the same `--allow`, entry by entry, and changes nothing. |
| `--set <id[=number],...>` | Applies the changes with these ids, separated by commas. Some take a number of your own (`=14`; `--list` shows the range); without one you get what Tunero recommends. An unknown id or a number outside the range is named and stops the run before anything changes. What does not fit this PC, is held by a policy of your organization or needs its own confirmation (see `--allow`) is named and left out, and the rest is applied. |
| `--undo <id,...>` | Undoes these changes of Tunero, also one to a service or a startup entry. One that Tunero did not make is named, which is no error. |
| `--setup <name>` | Switches to a setup you saved, or to `play` or `everyday`: undoes what another setup turned on and this one does not have, then applies its changes with the rules of `--set`. What you turned on yourself stays. |
| `--list` | Lists every change with its id, state, risk, number and whether it needs a restart, and changes nothing. |
| `--status` | Names every tweak with its state on this PC, and changes nothing. |
| `--allow <kinds>` | Lets `--apply`, `--set` and `--setup` do more without asking, separated by commas: `preview` (preview tweaks), `expert` (risky changes), `remove-apps` (only `--apply`: removes the apps the file names together with their data on this PC, which cannot be undone). Changes to the boot configuration, changes that can affect anti-cheat, changes that cannot be undone completely and those power plan settings stay in the app. |
| `--apply-recommended` | Applies the Overview's recommended list (fixes of problems found, then what the profile recommends for this PC) with the same rules: what needs its own confirmation is listed in the log, not applied, and nothing is applied for a result or recommendation ignored in the app, and no change you have undone since. |
| `--profile <id>` | The profile for `--apply-recommended`: gaming, laptopGaming, battery, office, quiet or lowEnd. Without it, the profile the window would use: the one saved in the app, the one that fits this PC best when none is saved, and Gaming when the saved one is not offered on this PC (a laptop profile on a desktop). |
| `--export <file>` | Writes the changes file the Changes page exports, to a new file. |
| `--include <parts>` | Adds opt-in parts to `--export`, separated by commas: `apps` (removed apps), `services` (service start types), `startup` (startup entries turned off), `existing` (settings that were already set without Tunero), `installed` (the installed apps winget knows), `power` (settings of the power plan you changed one by one). `--apply` changes services, startup entries and power plan settings only where the PC has them and its rules allow it, and lists removed apps without removing them (see `--allow`): Import in the app asks for them. |
| `--reapply` | Applies again the changes a Windows update reset, but none you chose to leave as it is; the opt-in task in Settings runs this after sign-in. |
| `--account <SID>` | Only for that task, which runs as SYSTEM: the account whose changes are applied again. Any other start ignores it. |
| `--undo-all` | Undoes every change of this app. |
| `--uninstall` | Opens the window with Settings > Uninstall's question; Uninstall under Windows' Installed apps starts this. |
| `--no-restore-point` | Continues when no restore point can be created (System Protection off); without it, nothing is changed then. |
| `--log <file>` | Also writes the result to a new text file (see above). |
| `--json` | Gives the result as JSON for scripts ([format](CONTRIBUTING.md#changes-file-and-json-result)): in the file of `--log`, or without one in the terminal. PowerShell waits for Tunero and gets its output only through a pipe: `$r = .\Tunero.exe --status --json \| ConvertFrom-Json`. |
| `--help` | Prints every switch with one line, and changes nothing. |

While `--apply`, `--apply-recommended`, `--set`, `--setup`, `--undo` or `--undo-all` changes the PC, a small Tunero window shows in the corner of the screen, so a sign-out or shutdown waits for the run instead of ending it halfway. `--reapply`, `--export`, `--plan`, `--status` and `--list` show no window.

More switches, such as `--report` for a scan as a Markdown file and `--build-media` with its exit code 11, are in [CONTRIBUTING](CONTRIBUTING.md#build-and-run).

Exit codes: 0 done (what was left out is in the log), 1 some changes failed, or with `--set`, `--undo` and `--setup` something they name was not done (what a setup has for other PCs does not count), 2 not a valid changes file, or `--export` could not write its file (an existing file is never overwritten), 3 no administrator rights, 4 no restore point, 5 another Tunero window or run was changing the PC for 5 minutes, 6 unexpected error (details in the log), 7 Windows version not supported, 8 the start was refused for safety (a profiler variable, or a data or runtime folder that other accounts can change), 9 unknown profile or one this PC does not offer (a laptop profile on a desktop), 10 unknown part for `--include` or unknown kind for `--allow`, 12 a search for the cause of a problem is running in Tunero, so nothing was changed, 13 the file of `--log` exists or cannot be created, so nothing was done, 14 a switch this version does not know, so nothing was started, 15 an unknown id for `--set` or `--undo` or an unknown setup, so nothing was changed, 16 a number that the change does not take, so nothing was changed.

## Building and contributing

Building from source, the project layout, the tests and how to add a tweak: [CONTRIBUTING.md](CONTRIBUTING.md). Bugs and ideas: open an issue. Security problems: see [SECURITY.md](SECURITY.md).

### License

Copyright (c) 2026 Joshua Zürn. Tunero is free software: you can use, study, change and share it under the [GNU General Public License version 3](LICENSE) (GPL-3.0-only). Versions you share, changed or not, must stay under the same license and come with their source code. It comes without warranty. Releases up to 0.7.1 were published under the PolyForm Strict License 1.0.0; later releases are under the GPL.

The exe contains third-party components under their own licenses (MIT, BSD-2-Clause, BSD-3-Clause, MPL-2.0, LGPL-2.1-or-later, Apache-2.0); the full texts are in the app under Settings > About > Licenses and listed in [docs/THIRD-PARTY-NOTICES.md](docs/THIRD-PARTY-NOTICES.md).

### Support

Tunero is free. If it helps you and you want to give something back, you can support its development on [Ko-fi](https://ko-fi.com/jozuern) (also linked in the app under Settings > About) or through [GitHub Sponsors](https://github.com/sponsors/jozuern). Support unlocks nothing: every feature is in the free exe. Bug reports and ideas help just as much.

### Credits

Tunero was built with the help of Claude, an AI assistant by Anthropic.
