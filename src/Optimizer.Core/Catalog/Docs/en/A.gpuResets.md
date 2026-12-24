# Graphics card stopped answering

## Summary
::: variant resets
::: if one
The graphics card or its driver failed once in the last 30 days. Typically the picture freezes or goes black for a moment.
:::
::: ifnot one
Faults of the graphics card or its driver in the last 30 days: {{count}}. Typically the picture freezes or goes black for a moment.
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
We read the events of the last 30 days: Windows' message that the display driver was reset (Display 4101), its reports about a graphics card that did not answer (live dumps 117, 141, 1A8 and 1B8) and the NVIDIA driver's own errors (nvlddmkm 13, 14 and 153). Entries within two minutes count as one fault. The driver's own errors count as one only when a program crashed or the PC went off at that moment, and those of a shutdown or a driver install are left out. A problem is three faults, two on one day, or one right before an unexpected shutdown. These numbers are our judgment.

## How to fix
::: variant resets
::: if sinceDriver
1. It began after the graphics driver of {{sinceDriver}} was installed. That is a hint, not proof. Go back to the version before it: Device Manager > **Display adapters** > your card > **Properties** > **Driver** > **Roll Back Driver**.
:::
1. Turn off overclocking and undervolting of the graphics card, in tools such as MSI Afterburner too [2].
::: if driverUrl
1. Install the newest graphics driver from {{driverUrl}} [2].
:::
::: ifnot driverUrl
1. Install the newest graphics driver from the maker of the card or PC [2].
:::
1. Check that the power cables of the card are plugged in firmly, that the power supply has enough wattage and that all fans spin [2].
::: include recoveryKey 3 4
1. Turn off the memory profile (XMP or EXPO) in the BIOS as a test: Microsoft names memory settings as a cause too [2].
1. If it keeps happening, test the card in another PC. If it fails there too, it is probably defective.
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
