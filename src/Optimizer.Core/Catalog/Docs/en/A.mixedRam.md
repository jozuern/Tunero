# Memory modules from different kits
::: status Ok,Unknown,Unsupported
# Memory modules
:::

## Summary
::: status Info
The memory modules have different part numbers or sizes, so they are not one matched kit. Mixed modules may not run their XMP or EXPO speed stably.
:::
::: status Ok
All memory modules are the same model and the same size.
:::
::: status Unknown,Unsupported,Problem
Windows does not tell us the model of every memory module, so we cannot compare them. If the PC runs stably, there is nothing to do.
:::

## Why it matters
Memory kits are validated for their rated speed only with the modules in that kit. Combining kits, even of the same speed, risks stability problems, XMP or EXPO not enabling, or a PC that does not boot [1]. Board makers recommend one matched set for two or four modules [2]. Unstable memory shows up as crashes and errors; memory that has to run below its profile costs frame rate.

## How we detected it
We read the part number and size of every module from Windows (`Win32_PhysicalMemory`). Different part numbers or sizes mean different kits. Two kits of the same model look identical here, so this check cannot detect them.

## How to fix
1. If the PC is stable and the memory runs at its rated speed (see the memory speed check), nothing needs to change.
::: include recoveryKey 3 4
1. If the PC crashes or the XMP or EXPO profile does not hold, test with the profile off first, then raise the speed again step by step.
1. For a lasting fix, use one matched kit of the total size you need, ideally from the board's memory support list (QVL) [2].

::: include noStart 5 6

## How to check the fix
Run the scan again. All modules should show the same part number and size.

## Sources
1. https://www.corsair.com/us/en/explorer/diy-builder/memory/can-i-mix-corsair-memory-kits/
2. https://www.asus.com/support/faq/1042256/
3. https://learn.microsoft.com/en-us/windows/security/operating-system-security/data-protection/bitlocker/recovery-overview
4. https://support.microsoft.com/en-us/windows/security/encryption/find-your-bitlocker-recovery-key
5. https://www.asus.com/support/faq/1014276/
6. https://www.asus.com/support/faq/1040820/
