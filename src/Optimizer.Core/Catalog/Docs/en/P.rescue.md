# Ways back when Windows does not start

## Summary
::: status Ok
The recovery environment is on, so this PC can repair itself, go back or be reset when Windows does not start.
:::
::: status Unknown,Unsupported,Info
Tunero could not read whether the recovery environment is on.
:::
::: status Problem
The recovery environment is off. If Windows does not start, this PC has no repair, no way back and no reset without a USB stick.
:::

## Why it matters
The Windows Recovery Environment is a small second Windows with the repair tools. It opens by itself after two failed starts in a row [1]. Everything that helps when Windows no longer starts is in there: Startup Repair, System Restore, point-in-time restore, the command prompt and resetting the PC. It is on in a fresh Windows [1] and goes missing when a drive is copied or repartitioned, or when a script turned it off to save space.

**Point-in-time restore** is the most complete way back. Windows 11 makes a copy of the whole Windows drive about once a day and keeps each for up to three days. It is on by default on Windows Home, and on Windows Pro without an organization, when the Windows drive has 200 GB or more [2]. Going back also takes back your own files on that drive: what you changed since the copy is lost, except files in OneDrive or another cloud [2].

**System Restore** only takes back system files and settings and leaves your files alone [3]. Both share the same space, and the oldest copies go first [2]. A restore point that Tunero made before your first change can therefore be gone after some days. Undo in Tunero does not need one.

## How we detected it
We read the state from the settings file of the recovery environment, whether System Protection is on for the Windows drive, and how many copies of that drive Windows keeps. The copies can only be listed with administrator rights, and Windows does not say which of its functions made one. Whether point-in-time restore is on cannot be read from here: see Settings > System > Recovery.

## How to fix
::: status Problem
1. Open the **Fix a problem** page in Tunero and use **Turn on the recovery environment** (in the simple view: **Turn on the repair tools of Windows**).
2. If Windows reports that its image is missing, it was deleted or its partition is gone. Settings > System > Recovery > "Fix problems using Windows Update" installs the current version of Windows again and keeps your files, apps and settings [4]. This option is missing while a policy delays updates, also one set by Tunero [4].
:::
::: status Unknown
Look yourself: open Terminal as administrator and run `reagentc /info`. The status of Windows RE should be "Enabled". If it is "Disabled", open the **Fix a problem** page in Tunero and use **Turn on the recovery environment**.
:::
::: status Ok,Unsupported,Info
Nothing to do.
:::
To go back when Windows does not start: switch the PC on and off twice while Windows starts, and the recovery environment opens. Select Troubleshoot, then Point-in-time restore, or System Restore under Advanced options.
::: if encrypted
The Windows drive of this PC is encrypted. The recovery environment asks for the recovery key before it goes back [2]. Check now, on another device, that you have it: https://aka.ms/myrecoverykey
:::

## How to check the fix
Scan again. "Recovery environment" should say "On".

## Sources
1. https://learn.microsoft.com/en-us/windows-hardware/manufacture/desktop/windows-recovery-environment--windows-re--technical-reference
2. https://learn.microsoft.com/en-us/windows/configuration/point-in-time-restore
3. https://support.microsoft.com/en-us/windows/experience/backup-recovery/recovery-options-in-windows
4. https://support.microsoft.com/en-us/Windows/Deployment/Install-Upgrade/fix-issues-by-reinstalling-the-current-version-of-windows
