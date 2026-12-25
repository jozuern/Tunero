# Registry backup to the RegBack folder

## Summary
Windows copies the system registry to the RegBack folder again during its automatic maintenance, as it did before Windows 10 1803. Takes about 100 MB; no effect on games.

## How it works
Since Windows 10 version 1803, Windows no longer backs up the registry hives to \Windows\System32\config\RegBack; the files there are 0 KB. Microsoft documents how to bring the old behavior back: EnablePeriodicBackup = 1 under Session Manager\Configuration Manager, then restart [1]. The copies are made by a Windows task named RegIdleBackup [1]. In our test on Windows 11 the restart alone made none: the files stayed at 0 KB until that task ran. Windows runs it by itself during its automatic maintenance, about every 10 days. For a first copy at once, open Terminal as administrator after the restart and run `schtasks /run /i /tn "\Microsoft\Windows\Registry\RegIdleBackup"`.

## Why it can help
A copy of the registry hives is a further way back if the registry gets damaged, besides restore points and Tunero's own backups.

## Evidence
Microsoft documents the setting and the backup task [1]. The article is written for Windows 10 and says the backup is made at the restart [1]. We tested Windows 11 26H2 in a virtual machine: without the setting the task ran and left the files at 0 KB; with it, the same task filled all five, about 95 MB together. Microsoft recommends restore points for recovering a damaged registry [1].

## Trade-offs & risks
The copies take disk space; Microsoft turned the backup off to reduce Windows' disk footprint [1]. Restoring from RegBack is a manual recovery step from the Windows recovery environment. Undo removes the setting; the copies already made stay.

## When not to use it
If disk space is tight, or if you rely on restore points and system images anyway.

## Sources
1. https://learn.microsoft.com/en-us/troubleshoot/windows-client/installing-updates-features-roles/system-registry-no-backed-up-regback-folder
