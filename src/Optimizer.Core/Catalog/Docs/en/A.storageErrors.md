# Drive errors

## Summary
::: variant defect
::: status Problem
Windows could not read or write a part of this drive in the last 30 days: {{disk}}. Back up your files now.
:::
::: status Info,Ok,Unknown,Unsupported
Windows could not read or write a part of an external or removed drive in the last 30 days: {{disk}}. Back up what is on it.
:::
:::
::: variant fileSystem
::: status Problem,Info
Windows found damage in the file system of {{disk}} in the last 30 days. Back up your files, then let Windows check the drive.
:::
:::
::: variant timeouts
::: status Problem,Info
::: if disk
A drive did not answer in time in the last 30 days ({{count}}). Windows names this one: {{disk}}. A loose cable, the drive or its driver can be behind it.
:::
::: ifnot disk
A drive did not answer in time in the last 30 days ({{count}}). Windows tried again and went on. A loose cable, the drive or its driver can be behind it.
:::
:::
:::
::: variant default
::: status Ok
::: if few
Drives answered late only now and then in the last 30 days. That needs no action.
:::
::: ifnot few
Windows logged no drive errors in the last 30 days.
:::
:::
::: status Unknown,Info,Unsupported,Problem
We could not read the System event log, so we do not know whether a drive had errors. Scan again.
:::
:::

## Why it matters
::: variant defect
A sector that cannot be read any more has lost its content. More can follow, and then files or Windows itself do not open any more.
:::
::: variant fileSystem
The file system is the list of where each file lies. Microsoft names bad sectors, and reads and writes that did not arrive, as causes of damage [1].
:::
::: variant timeouts
Windows waits for a drive that does not answer, then resets it or tries again. While it waits, programs hang. Microsoft calls an occasional timeout part of the normal operation; frequent ones point to a problem with the drive or its connection [2].
:::
::: variant default
A drive that reports errors can fail, and what is on it is lost then. Seen early, there is still time for a backup.
:::

## How we detected it
We read the drive events of the last 30 days from the System log: bad sectors and failed reads or writes (disk 7 and 154), repeated ones (disk 153), resets and errors of the drive controller (129 and 11) and damage in the file system (Ntfs 55, 98 and 131). A bad sector or damage is a problem from the first one on, on external drives a note. Late answers are a problem from three resets, two on one day, five repeats on two days, or right before an unexpected shutdown. What Windows writes about the same moment counts once. These numbers are our judgment. Windows numbers the drives anew when one is added: compare the name with Disk Management.

## How to fix
::: variant defect
1. Back up the files on this drive now, to another drive or the cloud.
1. Look at **Drive health** in this scan and test the drive with the tool of its maker.
1. On a desktop PC, check that the drive's cables are plugged in firmly.
1. If the test finds errors or more sectors follow, replace the drive.
:::
::: variant fileSystem
1. Back up the files on this drive now, to another drive or the cloud.
1. Open Terminal as administrator and run `chkdsk {{volume}} /scan` [1]. If it finds errors it cannot repair while Windows runs, run `chkdsk {{volume}} /f`; for the Windows drive this happens at the next restart.
1. If damage comes back, check the drive as well: **Drive health** in this scan, the tool of its maker and, on a desktop PC, the cables.
:::
::: variant timeouts
1. Back up important files, as long as the cause is not known.
1. On a desktop PC, check that the cables of the drives are plugged in firmly, or seat an M.2 drive again.
1. Install the newest firmware for the drive (with its maker's tool) and the newest chipset or storage driver from the maker of the mainboard or PC.
1. Look at **Drive health** in this scan. If the errors stay, test with another cable or slot.
:::
::: variant default
Nothing to do.
:::

## How to check the fix
Use the PC normally for a few days, then run the scan again. Old errors stay listed for 30 days: compare the date of the last one.

## Sources
1. https://learn.microsoft.com/en-us/troubleshoot/windows-server/backup-and-storage/troubleshoot-data-corruption-and-disk-errors
2. https://learn.microsoft.com/en-us/archive/blogs/ntdebugging/interpreting-event-153-errors
