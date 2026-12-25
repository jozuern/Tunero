# Intel 13th/14th gen: BIOS microcode update needed
::: status Ok,Unknown,Unsupported
# Intel 13th/14th gen: microcode in the BIOS
:::

## Summary
::: status Problem
Your BIOS provides microcode older than {{min}}. Intel recommends {{min}} or newer for 13th/14th gen desktop CPUs against voltage-related degradation. Update the BIOS soon.
:::
::: status Ok
Your BIOS provides microcode {{min}} or newer, which contains Intel's fixes for the 13th/14th gen instability.
:::
::: status Unknown,Info,Unsupported
We could not read which microcode your BIOS provides. Intel fixed a stability problem of these processors with BIOS updates, so check whether there is a newer one for your board.
:::

## Why it matters
Intel found that some 13th and 14th gen Core desktop processors requested voltages that were too high, which can age a clock circuit in the cores ("Vmin shift") and lead to system instability [1]. Intel addressed the root cause with microcode 0x12B, delivered through a BIOS update [1], and released 0x12F in May 2025 as a supplement for PCs that run for days under light load [2]. Intel recommends the latest BIOS with microcode 0x12F or newer together with the Intel Default Settings [4]. Because the aging builds up over time under high voltage [1], install the update as early as possible. This is a stability issue, not a performance tweak, so it is marked critical instead of getting an impact rating.

## How we detected it
We read the processor model and the microcode revision the BIOS loaded (`Firmware Record Version` in the processor's registry key; older builds: `Previous Update Revision`). Windows can load newer microcode itself, but the BIOS revision is what counts here, because the fix has to be active from power-on. Model list and minimum revision come from the catalog.

## How to fix
1. Note your board model ({{board}}) and open the board vendor's support page.
::: include supportPage
::: if min
1. Download the newest BIOS that lists Intel microcode {{min}} or newer.
:::
::: ifnot min
1. Download the newest BIOS for it.
:::
::: include recoveryKey 5 6
::: include flash
1. After the update, choose the **Intel Default Settings** power profile in the BIOS if offered [4].
1. If the PC still crashes with the new BIOS and Intel Default Settings, contact the PC vendor or Intel support. Intel supports affected customers with an exchange and extended the warranty for affected processors to up to five years from purchase [3][4].

::: include noStart 7 8

## How to check the fix
Run the scan again. The microcode from the BIOS should be {{min}} or newer.

## Sources
1. https://community.intel.com/t5/Processors/Intel-Core-13th-and-14th-Gen-Desktop-Instability-Root-Cause/m-p/1633442
2. https://community.intel.com/t5/Processors/Intel-Core-13th-and-14th-Gen-Vmin-Shift-Instabilty-Update-New/m-p/1686948
3. https://community.intel.com/t5/Processors/July-2024-Update-on-Instability-Reports-on-Intel-Core-13th-and/m-p/1617113
4. https://www.intel.com/content/www/us/en/support/articles/000102331/processors.html
5. https://learn.microsoft.com/en-us/windows/security/operating-system-security/data-protection/bitlocker/recovery-overview
6. https://support.microsoft.com/en-us/windows/security/encryption/find-your-bitlocker-recovery-key
7. https://www.asus.com/support/faq/1014276/
8. https://www.asus.com/support/faq/1040820/
