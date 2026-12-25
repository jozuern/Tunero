# Windows is installed on a hard disk
::: status Ok,Unknown,Unsupported
# Drive with Windows
:::

## Summary
::: status Problem
::: goal gaming
Windows runs from the hard disk {{disk}}. Startup, updates and loading in games are much slower than from an SSD.
:::
::: goal everyday,battery,quiet
Windows runs from the hard disk {{disk}}. Startup, updates and opening programs are much slower than from an SSD.
:::
:::
::: status Ok
Windows runs from an SSD ({{disk}}).
:::
::: status Unknown,Info,Unsupported
::: if disk
Windows does not say whether {{disk}} is an SSD or a hard disk. Search the web for the model name to find out.
:::
::: ifnot disk
We could not read which kind of drive Windows runs from.
:::
:::

## Why it matters
::: goal gaming
Windows reads many small files all the time: at startup, for updates, for the page file, for shader caches and when games load. A hard disk has to wait for the platter to turn before each random access: at 7200 rpm one turn takes 8.3 ms, so the average wait is about 4.2 ms before the head even moves [1]. An SSD has no moving parts and needs a fraction of that. With Windows on a hard disk, games can stutter whenever the system accesses the disk in the background.
:::
::: goal everyday,battery,quiet
Windows reads many small files all the time: at startup, for updates, for the page file and when a program opens. A hard disk has to wait for the platter to turn before each random access: at 7200 rpm one turn takes 8.3 ms, so the average wait is about 4.2 ms before the head even moves [1]. An SSD has no moving parts and needs a fraction of that. When Windows works in the background on a hard disk, other programs can have to wait too.
:::

## How we detected it
We find the disk that holds the Windows volume and read its media type from the Windows storage management interface.

## How to fix
1. Back up your photos and documents first, to an external drive or the cloud.
::: if laptop
1. Ask the laptop maker's support or a repair shop which SSD fits. If the laptop has room for one drive only, the SSD replaces the hard disk.
:::
::: ifnot laptop
1. Add an SSD (NVMe if the board has an M.2 slot, otherwise SATA).
:::
::: include recoveryKey 2 3
::: if laptop
1. Have Windows and your files copied to the SSD (cloning), or do it yourself with the SSD maker's program.
1. Keep the old hard disk until you have checked that everything is there.
:::
::: ifnot laptop
1. Move Windows: either install it fresh on the SSD (cleanest), or clone the system with the SSD manufacturer's migration tool.
1. Afterwards, set the SSD as the first boot drive in the BIOS. Keep the hard disk for files and media.
:::

## How to check the fix
Run the scan again. The Windows disk should show the media type "SSD".

## Sources
1. https://www.seagate.com/files/www-content/product-content/barracuda-fam/barracuda-new/en-us/docs/100817550m.pdf
2. https://learn.microsoft.com/en-us/windows/security/operating-system-security/data-protection/bitlocker/recovery-overview
3. https://support.microsoft.com/en-us/windows/security/encryption/find-your-bitlocker-recovery-key
