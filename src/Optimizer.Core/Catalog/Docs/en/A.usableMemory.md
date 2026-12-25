# Memory Windows can use

## Summary
::: status Problem
{{installed}} of memory are installed, but Windows can only use {{usable}}. A module may not be recognized, or a memory limit is set in Windows.
:::
::: status Info
::: variant graphics
{{installed}} of memory are installed and Windows can use {{usable}}. The integrated graphics most likely reserve the rest.
:::
::: variant unclear
{{installed}} of memory are installed and Windows can use {{usable}}. Integrated graphics may reserve the rest, but we could not read how much they take.
:::
::: variant edition
{{installed}} of memory are installed and Windows can use {{usable}}. Windows Home uses at most {{homeLimit}}, so this is expected.
:::
:::
::: status Ok
Windows can use {{usable}} of the {{installed}} of memory installed. That is normal: a small part is always reserved.
:::
::: status Unknown,Unsupported
We could not read how much of the memory Windows can use. Settings > System > About shows it.
:::

## Why it matters
Memory that Windows cannot use is paid for and does nothing. When games, the browser and Windows need more than what is left, Windows moves data to the disk, and that shows as stutter. A small difference is normal, because the BIOS and drivers reserve address space for devices [1].
::: variant graphics,unclear
Integrated graphics use part of the memory as video memory. Many BIOS versions let you choose how much. A large share can be right, for example on a handheld for games.
:::
::: variant edition
Microsoft limits Windows 11 Home and Windows 10 Home to {{homeLimit}} of memory. Windows Pro uses up to 2 TB [5]. Nothing is broken, the rest is just not used.
:::

## How we detected it
We compare the installed memory (the modules, and the amount in the firmware's tables [1]) with the amount Windows reports as usable. A result appears only when more than a quarter and more than 2 GB is missing. Both limits are our own choice. On Windows Home we count only the memory this edition can use [5]. We compare the missing part with the video memory that Windows lists for integrated graphics: if it is much larger than that, they do not explain it. The check cannot tell which of the causes below applies.

## How to fix
::: status Problem
1. Check for a limit in Windows, which some tweak guides set: press **Windows+R**, type `msconfig`, then **Boot > Advanced options**. **Maximum memory** must be off. The same limit can be set as `truncatememory` or `removememory` in the boot settings [2]. Restart after a change.
2. Shut down, unplug the PC and seat every memory module again until the latches click.
::: ifnot laptop
3. Start with one module at a time in the slot the manual names for a single module. A module that is missing in the BIOS on its own is faulty; if every module works alone, suspect the slot.
4. After a new processor cooler: too much pressure on one side can cost a memory channel. Loosen the cooler and tighten it evenly.
:::
::: if laptop
3. If the BIOS shows the missing amount too, have the maker or a workshop test the memory.
:::
:::
::: variant unclear
1. Check for a limit in Windows, which some tweak guides set: press **Windows+R**, type `msconfig`, then **Boot > Advanced options**. **Maximum memory** must be off. The same limit can be set as `truncatememory` or `removememory` in the boot settings [2]. Restart after a change.
1. Look in the BIOS for the size of the graphics memory (**UMA Frame Buffer Size**, **iGPU Memory** or **DVMT**). If it is about as large as the missing part, that is the reason.
1. If neither fits, shut down, unplug the PC and seat every memory module again until the latches click.
:::
::: variant edition
Nothing to do. Only another edition, such as Windows Pro, uses the rest.
:::
::: variant graphics
::: goal gaming
If you play on the integrated graphics, there is nothing to do. If you do not:
:::
::: goal everyday,battery,quiet
If your programs use the integrated graphics a lot, for example to edit videos, there is nothing to do. If they do not:
:::
::: include recoveryKey 3 4
::: include openBios
1. Look in the BIOS for the size of the graphics memory (**UMA Frame Buffer Size**, **iGPU Memory** or **DVMT**) and set it to **Auto** or a smaller value.
1. If the missing part stays, look for a limit in Windows: press **Windows+R**, type `msconfig`, then **Boot > Advanced options**. **Maximum memory** must be off: such a boot option keeps Windows from using all memory [2]. If it is, a module may not be recognized: shut down, unplug the PC and seat every module again.

::: include noStart 6 7
:::
::: status Ok,Unknown,Unsupported
Nothing to do.
:::

## How to check the fix
Run the scan again. Task Manager > Performance > Memory shows the missing part as **Hardware reserved**.

## Sources
1. https://learn.microsoft.com/en-us/windows/win32/api/sysinfoapi/nf-sysinfoapi-getphysicallyinstalledsystemmemory
2. https://learn.microsoft.com/en-us/windows-hardware/drivers/devtest/boot-parameters-to-manipulate-memory
3. https://learn.microsoft.com/en-us/windows/security/operating-system-security/data-protection/bitlocker/recovery-overview
4. https://support.microsoft.com/en-us/windows/security/encryption/find-your-bitlocker-recovery-key
5. https://learn.microsoft.com/en-us/windows/win32/memory/memory-limits-for-windows-releases
6. https://www.asus.com/support/faq/1014276/
7. https://www.asus.com/support/faq/1040820/
