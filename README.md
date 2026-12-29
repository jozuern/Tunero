<p align="center"><img src="docs/brand/tunero-icon-256.png" width="96" alt="Tunero icon"></p>

# Tunero

**Built to be the only PC optimizer you need on Windows 11.**

Tunero finds what really costs your games frame rate, fixes what it can and tells you how to fix the rest. It also does what tweak tools, debloat scripts and system utilities are used for: privacy, debloat, cleanup, startup, services and Windows Update. Every change is explained with sources, and every setting it changes is backed up first and can be undone. One exe for Windows 11 25H2 or newer (x64), in English and German.

**[tunero.dev](https://tunero.dev)** has a demo to try in the browser, and a page with sources for [every tweak](https://tunero.dev/tweaks/) and [every check](https://tunero.dev/checks/).

<p align="center"><img src="docs/screenshots/flow.gif" width="800" alt="The Overview after a scan, the confirmation of the recommended changes, the progress while a restore point is created, the result, the Changes page, and Undo all with the exact values"></p>

## Download

Get `Tunero.exe` from [tunero.dev](https://tunero.dev) or the [Releases](https://github.com/jozuern/Tunero/releases) page, or use a package manager:

| | Install |
|---|---|
| winget | `winget install jozuern.Tunero` |
| Chocolatey | `choco install tunero` |
| Scoop | `scoop bucket add tunero https://github.com/jozuern/scoop-bucket`, then `scoop install tunero/tunero` |

Tunero asks for administrator rights because most settings it changes are for the whole PC. SmartScreen may warn about a new release: "More info", then "Run anyway". winget and Chocolatey review every version first and can be a few days behind.

## Screenshots

<p align="center">
<img src="docs/screenshots/overview-en-dark.png" width="49%" alt="The Overview in the simple view: the result of the scan in one sentence with a button to improve 3 settings, a list of what is left to do, and tiles for what bothers you, such as Games stutter or The drive is full">
<img src="docs/screenshots/tweaks-en-dark.png" width="49%" alt="Windows tweaks in the simple view: four sets, such as Better for games and Less advertising, and the settings of the chosen one, each with a line on what you will notice and a switch where something can be changed">
<img src="docs/screenshots/system-info-en-dark.png" width="49%" alt="This PC in the full view, section Hardware: whether the parts run as they should, tiles for processor, memory, display, mainboard and Windows, and the details below">
<img src="docs/screenshots/search-en-dark.png" width="49%" alt="Search for defender: the reason why turning off Defender is not offered comes first, then what the app offers for Defender">
</p>

## What it does

- **Two views:** Simple shows what most people need, in plain words. Full shows every option with its exact values.
- **Scan and fix:** 67 read-only checks find real problems, such as a monitor at 60 Hz, memory without XMP or a game library on a hard disk. Tunero fixes what it can and gives you the steps for the rest.
- **Fix a problem:** pick what you notice, such as stutter, a slow start or no internet, and see what to try first.
- **260 catalog tweaks** for games, privacy, browsers, Windows AI, File Explorer and updates, each with impact, risk and sources. Save some as a setup and switch between setups.
- **Games:** what each anti-cheat asks for, the drive and graphics card of every game, NVIDIA driver settings, and a test that measures a game before and after a change.
- **Startup, services and tasks:** tables you can sort, filter and change several rows of at once, with signature checks and the other places programs hook into, as in Autoruns.
- **Remove and clean up:** 130 removable apps, desktop programs with what they left behind, 13 cleanup categories and a map of what takes up space.
- **Install and update:** common apps in one go, and one button for the updates of winget, Chocolatey, Scoop and the Microsoft Store. Drivers from Windows Update, one device at a time, with a way back.
- **Measure and repair:** frame rate benchmark, what limits a game, driver delays, live readings, every power plan setting, network and Windows repairs.
- **Reinstall Windows:** builds a Windows 11 ISO without the apps you don't want, and sets up the new PC with your profile and apps.
- **Move to another PC:** export and import your changes, in the app or on the [command line](#command-line).

## Why you can trust it

- **Undo:** the Changes page brings every setting back, also after a restart or an update. Removed apps, deleted files and what Windows itself deletes when a feature goes off (such as Recall snapshots) are the exception, and Tunero says so before. [What happened when everything was undone](https://tunero.dev/undo-test/).
- **Sources:** every check and tweak has a page that says what it does, how solid the evidence is and what it costs you.
- **No placebo sold as a boost:** popular tweaks that do nothing are left out, [with the reason](docs/not-included.md). Nine popular ones are still there for those who look for them, marked Disputed and rated 0 for games.
- **Honest labels:** about one in four tweaks use a value Microsoft does not document. They are marked, harmless and can be set back completely. **Preview** marks what is risky or not proven yet, and is never recommended.
- **Security stays on:** what turns off a security feature or touches the boot configuration needs "Allow risky changes" first, and is never recommended.
- **Nothing in the background:** no service, no tray icon, no telemetry, no account. At start Tunero asks GitHub for a new version, which you can turn off. [Privacy](docs/PRIVACY.md)

## Questions

**Will it make my games faster?** Often, when the scan finds a real problem. Most tweaks are about privacy and Windows settings and rate 0 for games. You can measure your own games in the app.

**Which Windows versions?** Windows 11 25H2 and newer, Home and Pro. Home has been tested less, and tweaks that need Pro are not offered there. On 24H2, which gets no more updates, Tunero still starts so you can undo.

**Can I use it on a work PC?** Ask your administrator first. Policies of your organization stay as they are.

**What does it not replace?** Display Driver Uninstaller for a clean driver removal, NVCleanstall for custom NVIDIA packages, Process Lasso's rules for running programs, and Rufus for writing an ISO to a USB drive.

**How do I uninstall it?** Settings > Uninstall. It offers to undo your changes first, then removes the app with its backups and settings. For a copy from winget, Chocolatey or Scoop it uses that package manager. Restore points, apps you installed and the PawnIO sensor driver stay. If PawnIO's driver file is still there after you removed PawnIO in Windows: find the oem file with the original name pawnio.inf in `pnputil /enum-drivers`, then run `pnputil /delete-driver <file> /uninstall`.

**Was this called PCOptimizer?** Yes, up to 0.7.3. Download `Tunero.exe` once by hand; your backups move over on the first start.

## Command line

Export your changes on one PC and apply them on the next, or name single changes. Run it from a terminal that runs as administrator:

```powershell
.\Tunero.exe --apply C:\Temp\my-changes.tunero.json | Out-Host
.\Tunero.exe --apply-recommended --profile gaming | Out-Host
.\Tunero.exe --set 'explorer.fileExtensions,updates.qualityUpdatesWeekLater=14' | Out-Host
```

Every switch, the exit codes and the JSON output: [docs/command-line.md](docs/command-line.md).

## Code signing

Releases since 1.2.3 are signed with a [Certum](https://www.certum.eu/) certificate; Windows shows the publisher as "Open Source Developer Joshua Zürn". Only `Tunero.exe` as built by the [release workflow](.github/workflows/release.yml) from a version tag on `main` is signed. [Joshua Zürn](https://github.com/jozuern), the only member of the project, reviews every pull request and signs each release himself.

To check a download, look at Properties > Digital Signatures, compare its SHA-256 with the `.sha256` file of the release, or run `gh attestation verify Tunero.exe --repo jozuern/Tunero`. The in-app update installs nothing without a valid release signature.

## Contributing and support

Bugs and ideas are welcome as [issues](https://github.com/jozuern/Tunero/issues), security problems as described in [SECURITY.md](SECURITY.md). Building from source and adding a tweak: [CONTRIBUTING.md](CONTRIBUTING.md).

Tunero is free, and support unlocks nothing. If it helps you, you can support it on [Ko-fi](https://ko-fi.com/jozuern) or through [GitHub Sponsors](https://github.com/sponsors/jozuern).

## License

Copyright (c) 2026 Joshua Zürn. [GPL-3.0-only](LICENSE), without warranty; releases up to 0.7.1 were under the PolyForm Strict License 1.0.0. The licenses of the components in the exe are in the app under Settings > About and in [docs/THIRD-PARTY-NOTICES.md](docs/THIRD-PARTY-NOTICES.md).

Tunero was built with the help of Claude, an AI assistant by Anthropic.
