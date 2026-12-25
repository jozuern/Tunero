# Hardware errors

## Summary
::: status Problem
::: if fatal
The hardware reported a fatal error in the last 30 days. Heat, overclocking and defective parts are typical causes.
:::
::: ifnot fatal
The hardware reported errors in the last 30 days ({{count}}) and corrected them itself. An unstable setting or a failing part can be behind them.
:::
:::
::: status Info
::: if one
The hardware reported an error in the last 30 days and corrected it itself. Nothing was lost. Watch whether more follow.
:::
::: ifnot one
The hardware reported errors in the last 30 days ({{count}}) and corrected them itself. Nothing was lost. Watch whether more follow.
:::
:::
::: status Ok
::: if few
The hardware corrected only single errors on a PCI Express link in the last 30 days. They need no action.
:::
::: ifnot few
The hardware reported no errors to Windows in the last 30 days.
:::
:::
::: status Unknown,Unsupported
We could not read the System event log, so we do not know whether the hardware reported errors. Scan again.
:::

## Why it matters
Processor, memory and PCI Express devices check their own work. A corrected error was already repaired by the hardware or the firmware when Windows hears about it. After a fatal one Windows stops with a blue screen, so that the error does no more damage [1]. For fatal errors Microsoft names heat, defective hardware, memory, a failing processor and overclocking as causes [2].
::: variant pcie
A PCI Express error names the device or the port that noticed it. Behind a port can be the card, its slot or a riser cable: the entry does not say which of them is at fault.
:::

## How we detected it
We read the events of Windows' hardware error log (WHEA-Logger) of the last 30 days from the System log: 18 to 21, 28 and 29 for the processor, 22, 23 and 46 to 49 for the memory, 16, 17, 40 and 41 for PCI Express, and 1, 2, 24 to 27 and 42 to 45 for other or unnamed parts. One fatal error is a problem. Corrected errors of the processor or memory are one from three on, or when the PC also shut down unexpectedly on that day. Corrected PCI Express errors count from ten a day on, and are a problem only when the graphics card or drive behind them has faults too. Corrected errors of other parts are a note. These numbers are our judgment, Microsoft names none.

## How to fix
::: status Problem,Info
::: variant processor,memory,other
::: include recoveryKey 4 5
1. Turn off all overclocking and undervolting as a test, and the memory profile (XMP or EXPO) in the BIOS too. If no new errors follow, turn the settings back on one at a time.
1. Check that all fans spin and how hot the processor gets under load (throttling check on the Performance page in Tunero) [2].
1. Test the memory with Windows Memory Diagnostic: press Windows+R, type `mdsched.exe` and let the PC restart. Press F1 during the test for the extended one [3]. A test without errors does not prove that the memory is fine.
1. Install the newest BIOS from the maker of the mainboard or PC.
1. If errors keep coming with everything at its default, have the processor and memory checked by the seller or maker.
:::
::: variant pcie
1. Turn the PC off, pull the plug and seat this card or drive firmly again: **{{device}}**. If it runs on a riser cable, test it without the cable.
1. Install the newest driver for it.
::: include recoveryKey 4 5
1. Install the newest BIOS from the maker of the mainboard or PC. If the errors stay, set the slot one PCI Express generation lower there as a test.
:::
:::
::: status Ok,Unknown,Unsupported
Nothing to do.
:::

## How to check the fix
Use the PC normally for a few days, then run the scan again. Old errors stay listed for 30 days: compare the date of the last one.

## Sources
1. https://learn.microsoft.com/en-us/windows-hardware/drivers/whea/hardware-errors-and-error-sources
2. https://learn.microsoft.com/en-us/windows-hardware/drivers/debugger/bug-check-0x124---whea-uncorrectable-error
3. https://learn.microsoft.com/en-us/windows-hardware/drivers/debugger/bug-check-0x154--unexpected-store-exception
4. https://learn.microsoft.com/en-us/windows/security/operating-system-security/data-protection/bitlocker/recovery-overview
5. https://support.microsoft.com/en-us/windows/security/encryption/find-your-bitlocker-recovery-key
