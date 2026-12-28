# Command line

Tunero can apply, undo and list changes without its window, for a fresh install, several PCs or a script. `--help` prints every switch.

```powershell
.\Tunero.exe --list | Out-Host
.\Tunero.exe --set 'explorer.fileExtensions,updates.qualityUpdatesWeekLater=14' | Out-Host
.\Tunero.exe --setup 'Play' | Out-Host
Start-Process Tunero.exe -ArgumentList '--apply', 'C:\Temp\my-changes.tunero.json', '--log', 'C:\Temp\apply.txt' -Verb RunAs -Wait
```

- The terminal has to run as administrator. It does not wait for Tunero by itself: `| Out-Host` (in cmd `start /wait`) makes it wait.
- Give full paths: a run started as administrator may not begin in your folder.
- Ctrl+C or a closed terminal does not cut a change off halfway, and a sign-out or shutdown waits for a run that changes the PC.

## Switches

| Switch | Effect |
|---|---|
| `--apply <file>` | Applies a changes file from Export. Preview, risky and anti-cheat sensitive changes and power plan settings with a consequence you should know are listed, not applied (see `--allow`). What a policy of your organization holds is left out and named. Apps to install are only named. |
| `--plan <file>` | Says entry by entry what `--apply` would do, and changes nothing. |
| `--set <id[=number],...>` | Applies the changes with these ids. Some take a number of your own (`=14`; `--list` shows the range), otherwise you get the recommended one. An unknown id or a number outside the range stops the run before anything changes. What does not fit this PC or needs its own confirmation is named and left out. |
| `--undo <id,...>` | Undoes these changes of Tunero, also one to a service or a startup entry. |
| `--setup <name>` | Switches to a setup you saved, or to `play` or `everyday`: takes back what the setup before turned on, then applies its changes with the rules of `--set`. What you turned on yourself stays. |
| `--apply-recommended` | Applies the Overview's recommended list: fixes of problems found, then what the profile recommends for this PC. What needs its own confirmation is listed, not applied. What you ignored or undid stays as it is. |
| `--profile <id>` | The profile for `--apply-recommended`: gaming, laptopGaming, battery, office, quiet or lowEnd. Without it, the one saved in the app, or the one that fits this PC best. |
| `--allow <kinds>` | Lets `--apply`, `--set` and `--setup` do more: `preview`, `expert` (risky changes), `remove-apps` (only `--apply`: removes the apps the file names with their data, which cannot be undone). Changes to the boot configuration, that can affect anti-cheat or that cannot be undone completely stay in the app. |
| `--list` | Lists every change with its id, state, risk, number and whether it needs a restart. Changes nothing. |
| `--status` | Names every tweak with its state on this PC. Changes nothing. |
| `--export <file>` | Writes the changes file of the Changes page, to a new file. |
| `--include <parts>` | Adds parts to `--export`: `apps` (removed apps), `services`, `startup` (entries turned off), `existing` (what was set without Tunero), `installed` (installed apps winget knows), `power` (single power plan settings). |
| `--undo-all` | Undoes every change of Tunero. |
| `--reapply` | Applies again what a Windows update reset, but nothing you chose to leave. The optional task in Settings runs this after sign-in. |
| `--account <SID>` | Only for that task: the account whose changes are applied again. |
| `--uninstall` | Opens the window with the question of Settings > Uninstall. |
| `--no-restore-point` | Goes on when no restore point can be created (System Protection off). Without it, nothing is changed then. |
| `--log <file>` | Also writes the result to a new text file. An existing file is never overwritten: use a new name for each run. |
| `--json` | Gives the result as JSON (below), in the file of `--log` or in the terminal. |
| `--help` | Prints every switch with one line. |

`--report <file.md>` writes a scan with all explanations as a Markdown file, without a window.

## Exit codes

| Code | Meaning |
|---|---|
| 0 | done; what was left out is in the log |
| 1 | some changes failed, or something that `--set`, `--undo` or `--setup` names was not done |
| 2 | not a valid changes file, or `--export` could not write its file |
| 3 | no administrator rights |
| 4 | no restore point |
| 5 | another Tunero was changing the PC for 5 minutes |
| 6 | unexpected error (details in the log) |
| 7 | Windows version not supported |
| 8 | the start was refused for safety: a profiler variable, or a data folder other accounts can change |
| 9 | unknown profile, or one this PC does not offer |
| 10 | unknown part for `--include` or unknown kind for `--allow` |
| 11 | the install media could not be built |
| 12 | a search for the cause of a problem is running in Tunero, so nothing was changed |
| 13 | the file of `--log` exists or cannot be created, so nothing was done |
| 14 | a switch this version does not know, so nothing was started |
| 15 | an unknown id or setup, so nothing was changed |
| 16 | a number the change does not take, so nothing was changed |

## JSON result

```powershell
$r = .\Tunero.exe --status --json | ConvertFrom-Json
```

| Field | Meaning |
|---|---|
| `kind`, `format` | `tunero-report`, 1. The number goes up when a field or a word changes its meaning or goes away. New ones can come without that, so ignore what you do not know. |
| `app`, `windows`, `command`, `exitCode` | Tunero's version, the Windows build, the switch that ran and its exit code |
| `restart` | whether something applied works only after a restart |
| `messages` | the lines of the text log, in the app's language |
| `items` | one entry each: `part`, `id`, `title`, `result` and what applies of the fields below |

| Field of an entry | Words |
|---|---|
| `part` | `change`, `priority`, `service`, `startup`, `removedApp`, `installedApp`, `profile`, `powerSetting` |
| `result` with `--status` and `--list` | `applied`, `notApplied`, `partial`, `notApplicable`, `unsupported`, `appliedIneffective`, `revertedByWindows`, `enforcedByPolicy`, `pendingRestart`, `undoPendingRestart` |
| `result` with `--plan` | `wouldApply`, `wouldRemove`, `blocked`, `needsApp`, `skipped` |
| `result` after a run | `applied`, `appliedIneffective`, `failed`, `blocked`, `nothingToDo`, `needsRestorePointDecision`, `removed`, `undone`, `notUndone`, `needsApp`, `skipped` |
| `reason` (why it was skipped) | `alreadySet`, `notForThisPc`, `notOnThisPc`, `notAllowed`, `setByPolicy`, `unknown`, `noWinget`, `valueNotAllowed` |
| `needs` (what keeps it for the app) | `preview`, `expert`, `boot`, `antiCheat`, `notReversible`, `caution` (a power plan setting whose consequence `text` names) |
| `risk`, `needsRestart`, `min`, `max`, `value` | with `--status` and `--list`: `safe`, `moderate` or `expert`, whether it needs a restart, and the range and current number of a change that takes one |
| `text`, `restart`, `byTunero`, `left` | a sentence for people, restart needed, changed by Tunero, turned back and left that way |
| `windowsDefault` | `same`, `different`, `unknown` |

## Changes file

Export writes a `.tunero.json` file with ids, keys and numbers, never a path or a command. What an entry does is in the signed exe, and every import checks each entry against the PC. Versions before 2.0 read the file and skip the parts they do not know.

## Install media

`--build-media <request.json>` builds the ISO of Reinstall Windows without the window. "Save choices" on that page writes the request file. The media itself starts `--first-sign-in` once on the new PC; started by hand it does nothing.

| Switch | Effect |
|---|---|
| `--build-media <request.json>` | Builds the ISO the file describes, with the progress in the terminal and in `--log`. It deletes saved builds that could be resumed. |
| `--first-sign-in` | Installs Tunero and applies the chosen profile at the first sign-in of a PC installed from that ISO. |
