# Graphics card stopped answering
::: status Ok,Unknown,Unsupported
# Resets of the graphics driver
:::

## Summary
::: variant resets
::: status Problem,Info
::: if one
The graphics card or its driver failed once in the last 30 days. Typically the picture freezes or goes black for a moment.
:::
::: ifnot one
Faults of the graphics card or its driver in the last 30 days: {{count}}. Typically the picture freezes or goes black for a moment.
:::
:::
:::
::: variant driverErrors
The NVIDIA driver logged errors in the last 30 days ({{count}}). NVIDIA does not say what they mean. Without a black screen or a crash there is nothing to do.
:::
::: variant default
::: status Ok
Windows did not have to reset the graphics card in the last 30 days.
:::
::: status Unknown,Info,Unsupported,Problem
We could not read the event logs, so we do not know whether the graphics card stopped answering. Scan again.
:::
:::

## Why it matters
When the graphics card does not finish a task within two seconds, Windows takes it for frozen and resets it. You see a flicker or a black screen, and some programs show nothing or close afterwards. When it happens more than five times within a minute, Windows stops with a blue screen [1]. Microsoft names an outdated driver, overclocking, memory settings, too little cooling or power, and defective parts as causes [2].

## How we detected it
We read the events of the last 30 days: Windows' message that the display driver was reset (Display 4101), its reports about a graphics card that did not answer (live dumps 117 and 141 [2][5]) or about a black screen (1A8 and 1B8 [6][7]) and the NVIDIA driver's own errors (nvlddmkm 13, 14 and 153). A black screen report that someone asked for, with the key combination, the volume keys or a long press of the power button, does not count as a fault. Entries within two minutes count as one fault. The driver's own errors count as one only when a program crashed or the PC went off at that moment, and those of a shutdown or a driver install are left out. A problem is three faults, two on one day, or one right before an unexpected shutdown. These numbers are our judgment.

## How to fix
::: variant resets
::: if sinceDriver
1. It began after the graphics driver of {{sinceDriver}} was installed. That is a hint, not proof. Go back to the version before it.
::: if nvidia
   Remove the NVIDIA graphics driver under **Settings > Apps > Installed apps** and install the older version from {{driverUrl}}. NVIDIA advises against **Roll Back Driver** in Device Manager, because it does not reliably restore all files [8].
:::
::: ifnot nvidia
   Device Manager > **Display adapters** > your card > **Properties** > **Driver** > **Roll Back Driver**.
:::
:::
1. Turn off overclocking and undervolting of the graphics card, in tools such as MSI Afterburner too [2].
::: if driverUrl
1. Install the newest graphics driver from {{driverUrl}} [2].
:::
::: ifnot driverUrl
1. Install the newest graphics driver from the maker of the card or PC [2].
:::
::: if laptop
1. Microsoft names too little cooling as a cause [2]: keep the air vents free (not on soft surfaces) and check that the fans spin.
1. If it keeps happening, have the laptop checked by its maker or a repair shop.
:::
::: ifnot laptop
1. Check that the power cables of the card are plugged in firmly, that the power supply has enough wattage and that all fans spin [2].
::: include recoveryKey 3 4
1. Turn off the memory profile (XMP or EXPO) in the BIOS as a test: Microsoft names memory settings as a cause too [2].
1. If it keeps happening, test the card in another PC. If it fails there too, it is probably defective.
:::
:::
::: variant driverErrors
1. Only if you also see black screens or crashes: turn off overclocking of the graphics card and install the newest driver.
:::
::: variant default
Nothing to do.
:::

## How to check the fix
Use the PC for a few days as you usually do, then run the scan again. Old faults stay listed for 30 days: compare the date of the last one.

## Sources
1. https://learn.microsoft.com/en-us/windows-hardware/drivers/display/timeout-detection-and-recovery
2. https://learn.microsoft.com/en-us/windows-hardware/drivers/debugger/bug-check-0x117---video-tdr-timeout-detected
3. https://learn.microsoft.com/en-us/windows/security/operating-system-security/data-protection/bitlocker/recovery-overview
4. https://support.microsoft.com/en-us/windows/security/encryption/find-your-bitlocker-recovery-key
5. https://learn.microsoft.com/en-us/windows-hardware/drivers/debugger/bug-check-0x141---video-engine-timeout-detected
6. https://learn.microsoft.com/en-us/windows-hardware/drivers/debugger/bug-check-0x1a8--video-dxgkrnl-black-screen-livedump
7. https://learn.microsoft.com/en-us/windows-hardware/drivers/debugger/bug-check-0x1b8--video-miniport-black-screen-livedump
8. https://us.download.nvidia.com/Windows/621.40/621.40-geforce-win11-x64-release-notes.pdf
