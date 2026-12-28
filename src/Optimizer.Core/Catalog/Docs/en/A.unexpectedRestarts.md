# Unexpected shutdowns

## Summary
::: variant stop
::: status Problem
Unexpected shutdowns in the last 30 days: {{count}}. At least one followed a Stop error ({{stopCode}}), so Windows crashed.
:::
:::
::: variant power
::: status Problem
Unexpected shutdowns in the last 30 days: {{count}}. No Stop error was recorded: power loss, a hang or a forced power off.
:::
:::
::: variant once
::: if powerButton
The PC was turned off once by holding the power button in the last 30 days. If that was you, there is nothing to do.
:::
::: ifnot powerButton
The PC went off once in the last 30 days without shutting down, for example because of a power cut. Windows recorded no error. If it does not happen again, there is nothing to do.
:::
:::
::: variant default
::: status Ok
The PC did not shut down unexpectedly in the last 30 days.
:::
::: status Unknown,Info,Unsupported,Problem
We could not read the System event log, so we do not know whether the PC shut down unexpectedly. Scan again.
:::
:::

## Why it matters
When the PC shuts down unexpectedly, Windows logs event 41 at the next start. Such a shutdown can be caused by an interruption of the power supply or by a Stop error (blue screen) [1]. Without a Stop error code, Microsoft points to the power supply, a hang that was ended with the power button, overclocking, the memory and overheating [1].
::: variant once
One such shutdown is not proof of a fault: a power cut, a pulled plug or, on a laptop, an empty battery is enough [1]. Work you had not saved is lost, though. If it happens again, it is worth a closer look.
:::
::: variant stop,power,default
Every unexpected shutdown loses unsaved work and can corrupt files [1].
:::

## How we detected it
We read the Kernel-Power events with ID 41 of the last 30 days from the System log, and Windows' own crash reports (event 1001). When the event holds a Stop error code (`BugcheckCode`), Windows crashed; when `PowerButtonTimestamp` is set, the PC was turned off by holding the power button [1].
::: if powerButton
At least one of these shutdowns was done with the power button.
:::
::: variant stop,power
When Tunero changed something and there is at least a week before and after it, we count the shutdowns on both sides. The order in time is a hint, not proof of the cause.
:::

## How to fix
::: variant stop
::: if meaning_en
What the Stop codes say. A code points to a part of the PC, it does not prove that this part is broken:

{{meaning_en}}
:::
::: if mixed
The codes point to different parts. Memory that is not stable can show up as many different codes, so it comes first.
:::
::: if onlySinceChanges
1. The PC did not shut down unexpectedly in the week before your last changes with Tunero ({{changesDay}}), and has since. Undo them on the **Changes** page as a test and see whether it stops.
:::
::: if windowsUpdate
1. A Windows update was installed in the week before it began. If the steps below do not help, open Settings > Windows Update > **Update history** > **Uninstall updates**. Microsoft advises to reinstall your version of Windows first (Settings > System > **Recovery**), and an update you remove can leave a security hole open [5].
:::
::: if steps_en
{{steps_en}}
:::
::: ifnot meaning_en
1. Look up the Stop error code {{stopCode}} in Microsoft's bug check reference [2] to see which part of the system it points to.
1. Update the graphics, chipset and network drivers.
:::
::: if bios
::: include recoveryKey 3 4
:::
::: if biosSteps_en
{{biosSteps_en}}
:::
::: ifnot meaning_en
1. Turn off overclocking and memory profiles (XMP or EXPO) for a test. If the crashes stop, those settings were not stable [1].
1. Look for a newer BIOS on the website of the maker of your PC or mainboard. An update that is cut off can keep the PC from starting: if it crashes often, have a repair shop do it.
:::
:::
::: variant power
::: if laptop
1. If the battery ran empty or you turned the laptop off with the power button on purpose, there is nothing to fix.
:::
::: ifnot laptop
1. If the power went out or you turned the PC off with the power button on purpose, there is nothing to fix.
:::
::: if onlySinceChanges
1. The PC did not shut down unexpectedly in the week before your last changes with Tunero ({{changesDay}}), and has since. Undo them on the **Changes** page as a test and see whether it stops.
:::
::: if laptop
1. Back up your photos and documents first, to an external drive or the cloud.
1. Does it happen when the laptop is hot? Keep its air vents free, do not use it on a blanket or cushion, and have the dust removed from its fan.
1. Does it happen only on battery? Then the battery may be worn: look at **This PC**, Drives and battery. If it happens only with the charger plugged in, try another charger that fits the laptop.
1. If it keeps happening, take the laptop to a repair shop and show them the list on the **This PC** page.
:::
::: ifnot laptop
1. Back up your photos and documents first, to an external drive or the cloud.
1. Check that the power supply has enough wattage for the installed parts [1].
::: include recoveryKey 3 4
1. Turn off overclocking and memory profiles (XMP or EXPO) for a test, and check temperatures under load (throttle check on the Measure page in Tunero) [1].
1. If it keeps happening, take the PC to a repair shop and show them the list on the **This PC** page.
:::
:::
::: variant once
1. Think back: was there a power cut, was the plug pulled, or did you hold the power button because the PC was stuck? Then there is nothing to fix.
1. If you do not know why, wait. If it happens again within 30 days, this note becomes a problem and shows what to check.
:::
::: variant default
Nothing to do.
:::

## How to check the fix
Run the scan again after a few days of normal use. No new unexpected shutdowns should be listed.

## Sources
1. https://learn.microsoft.com/en-us/troubleshoot/windows-client/performance/event-id-41-restart
2. https://learn.microsoft.com/en-us/windows-hardware/drivers/debugger/bug-check-code-reference2
3. https://learn.microsoft.com/en-us/windows/security/operating-system-security/data-protection/bitlocker/recovery-overview
4. https://support.microsoft.com/en-us/windows/security/encryption/find-your-bitlocker-recovery-key
5. https://support.microsoft.com/en-us/windows/how-to-uninstall-a-windows-update-c77b8f9b-e4dc-4e9f-a803-fdec12e59fb0
