# Memory below its rated speed (XMP / EXPO)
::: status Ok,Unknown,Unsupported
# Memory speed (XMP / EXPO)
:::

## Summary
::: status Problem
Your memory is rated for {{rated}} MT/s but runs at {{configured}} MT/s. Turning on {{profileName}} in the BIOS usually lets it run at its rated speed.
:::
::: status Ok
Your memory runs at its rated speed of {{rated}} MT/s. Nothing to change.
:::
::: status Info
::: variant fourDimms
Four DDR5 modules run at {{configured}} MT/s, below the kit's {{rated}} MT/s. AMD specifies DDR5-3600 for four modules on Ryzen, so this is expected.
:::
::: variant fourDimmsIntel
Four DDR5 modules run at {{configured}} MT/s, below the kit's {{rated}} MT/s. Intel specifies {{fourDimmMts}} MT/s or less for four modules on this processor, so this is expected.
:::
::: variant laptop
Your memory is rated for {{rated}} MT/s but runs at {{configured}} MT/s. Most laptops fix the memory speed, so there may be no setting for it.
:::
::: variant intelMaybe
Your memory is rated for {{rated}} MT/s but runs at {{configured}} MT/s, the speed Intel specifies for your processor. Some boards like yours can raise it with XMP, others offer no such setting.
:::
::: variant intelLocked
Your memory runs at {{configured}} MT/s, the speed Intel specifies for your processor. Boards whose chipset has no memory overclocking, such as B460 and H470, cannot raise it with XMP.
:::
::: variant standardModules
Your memory is rated for {{rated}} MT/s and runs at {{configured}} MT/s. These are standard modules without a fast profile: the processor or the number of modules sets the limit.
:::
::: variant maybeStandard
Your memory is rated for {{rated}} MT/s but runs at {{configured}} MT/s. At least one module may be a standard one without a fast profile. If the BIOS offers XMP or EXPO, it may run faster.
:::
::: variant baseSpeed
Your memory runs at {{configured}} MT/s, a standard speed. We do not know this model. If the sticker or box shows a higher number, turn on XMP or EXPO in the BIOS.
:::
:::
::: status Unknown,Unsupported
::: if configured
::: variant laptop
Your memory runs at {{configured}} MT/s. We do not know this model, so we cannot say whether it could run faster. Most laptops fix the memory speed, so there may be no setting for it.
:::
::: variant default
Your memory runs at {{configured}} MT/s. We do not know this model, so look at the sticker on the module: a higher number there usually means the fast profile is off.
:::
:::
::: ifnot configured
We could not compare your memory with its rating. Compare "Speed" in Task Manager > Performance > Memory with the number on the sticker of the module.
:::
:::

## Why it matters
Memory modules first start at a safe standard speed (JEDEC) [1]. The faster speed on the box is stored as a profile (Intel XMP, AMD EXPO) that must be switched on in the BIOS [1][2]. ASUS boards show **DOCP** when the kit carries the other vendor's profile, for example an XMP kit on an AMD board [3]. Intel and AMD describe these profiles as memory overclocking, and Intel notes that changing clock or voltage can affect warranties and reduce stability [1][2]. Without the profile, the memory runs slower than its rating, and games that depend on memory bandwidth and latency lose frame rate. TechSpot measured 13 games with DDR5 at base speed and with the profile: 12 % more on average for a Ryzen 7 7700X and 11 % for a Core i7-12700K, up to 17 % and 20 % with 29 % and 31 % better 1 % lows in Hogwarts Legacy, but only 4 % for a Ryzen 7 7800X3D, whose large cache hides memory speed, and for a Core i7-14700K [18].
::: variant laptop
Most laptops do not offer XMP; their memory speed is fixed by the manufacturer.
:::
::: variant fourDimms
With four DDR5 modules, AMD specifies DDR5-3600 for Ryzen 7000 and 9000 processors [4][5]. A speed below the kit's rating is therefore expected and not a missing setting.
:::
::: variant fourDimmsIntel
With two DDR5 modules per channel (four modules), Intel's datasheets specify 4000 MT/s for single-rank and 3600 MT/s for dual-rank modules on 13th and 14th generation Core processors [16], and 4800 and 4400 MT/s on Core Ultra 200S processors [17]. A speed below the kit's rating is therefore expected; XMP would run the modules above Intel's specification.
:::
::: variant intelLocked,intelMaybe
For 8th to 10th generation Intel Core processors, Intel lists chipsets such as B360, H370, B460 and H470 as not supporting memory overclocking, while Z370, Z390 and Z490 do, and so do Z590, B560 and H570, which also take 10th generation processors [9][10][11][12][13][19][20][21][22][23][24][25]. On such a board the memory runs at the speed the processor is specified for, for example DDR4-2666 for a Core i5-9400F and DDR4-2933 for a Core i7-10700 [14][15], whatever the kit's XMP profile says. Your board ({{board}}) was not recognized as a Z370, Z390, Z490, Z590, B560 or H570 model.
:::

::: variant standardModules
Standard modules start at their full speed by themselves, as far as the processor and the board allow it. Processors have a highest memory speed they are specified for, and it falls when four modules are installed. There is no profile to switch on, and nothing is broken.
:::
::: variant maybeStandard
Some modules have no profile: they start at their full speed by themselves, as far as the processor and the board allow it. The name of at least one of your modules fits such a standard module, or a kit whose profile adds no speed. If all of them are of that kind, there is nothing to switch on and nothing is broken.
:::

## How we detected it
We read every memory module from Windows (WMI): part number and the speed the memory currently runs at (`ConfiguredClockSpeed`). The rated speed comes from the part number, decoded with the catalog's tables for Corsair, G.Skill, Kingston, Crucial, TeamGroup, Patriot, ADATA, Lexar, KLEVV, PNY, Silicon Power, V-Color and Apacer. `Win32_PhysicalMemory.Speed` is not used for this because it usually reports the standard speed. Unknown part numbers give "Unknown". When such a module runs at exactly a standard speed (DDR4-2133, 2400 or 2666, DDR5-4800, 5200 or 5600), you get a note, because a kit falls back to such a speed while its profile is off. In both cases, compare the speed on the kit's label with the current speed yourself. Tunero shows the part number with the result. If the name of a module fits a standard module as well as a kit with a profile, or a standard module sits next to a kit, you get a note instead of a problem. Four DDR5 modules on a Ryzen processor that run below the kit's rating give information instead of a problem, because of AMD's specification; the same on a 13th or 14th generation Intel Core or a Core Ultra 200S processor, for which Intel specifies a lower speed with four modules. So does memory at the speed Intel specifies for the processor, with an 8th to 10th generation Intel desktop processor on a board whose name does not show a Z370, Z390, Z490, Z590, B560 or H570 chipset (prebuilt PCs often report only a part code; the ASUS ROG Maximus X to XIII count as Z boards). The chipset decides here, not the board: a B560 or H570 board may still offer no XMP setting with a 10th generation processor, and then there is nothing to change.

## How to fix
::: variant fourDimms,fourDimmsIntel
Nothing to do. If you want the kit's full speed, two modules are needed instead of four.
:::
::: variant intelLocked
There is nothing to do on a board whose chipset has no memory overclocking. If your board does have a Z370, Z390, Z490, Z590, B560 or H570 chipset, look for **XMP** on the overclocking or "Tweaker" page of the BIOS, select the first profile and save. A faster kit only pays off on such a board.
:::
::: variant standardModules
Nothing to do. Only a processor specified for faster memory, or two modules instead of four, would let these modules run at their full speed.
:::
::: status Ok
Nothing to do.
:::
::: status Problem,Info,Unknown
::: variant baseSpeed
Look at the sticker on a module, the box or your order for a number such as 6000 or "PC5-48000" (that is 6000 times 8). If it is not higher than {{configured}}, there is nothing to do. Otherwise:
:::
::: variant default,laptop,intelMaybe,maybeStandard,baseSpeed
::: status Unknown
Only if the number on the module is higher than the speed the memory runs at:
:::
::: include recoveryKey 7 8
1. Restart into the BIOS: **Settings > System > Recovery > Advanced startup > Restart now**, then **Troubleshoot > Advanced options > UEFI Firmware Settings** (on some versions "UEFI Settings") [6].
::: if biosRestart
   **Restart into the BIOS** on the **Fix a problem** page in Tunero goes there directly.
:::
::: if biosKey
   On this PC, pressing **{{biosKey}}** during the start opens it too.
:::
::: ifnot biosKey
   Many PCs also open it when you press **Del** or **F2** during the start.
:::
::: variant laptop
1. Look for a memory profile setting (**XMP** or **EXPO**). Most laptops have none, and then there is nothing to change.
:::
::: variant default,intelMaybe,maybeStandard,baseSpeed
::: if menuPath
1. On your {{board}}: **{{menuPath}}**.
::: if menuUnverified
   This path is not yet checked against the manual for your board. Menu names differ between boards and BIOS versions, so search for the setting by name if the path does not match.
:::
:::
::: ifnot menuPath
1. Look for the memory profile setting: **XMP**, **EXPO**, **DOCP** or **A-XMP**, usually on the overclocking or "Tweaker" page.
:::
:::
::: variant maybeStandard
   If the BIOS offers no such setting or no profile, there is nothing to change.
:::
::: variant intelMaybe
   If the board offers no such setting with your 10th generation processor, there is nothing to change.
:::
1. Select the first profile, save and exit (usually **F10**).
1. If the PC crashes with the profile, update the BIOS first, or try the second profile. If it stays unstable, turn the profile off again: a stable PC at standard speed is better than an unstable fast one.

::: include noStart 26 27
:::
:::

## How to check the fix
Run the scan again. Current speed should equal the rated speed. Task Manager > Performance > Memory > **Speed** shows the same value.

## Sources
1. https://www.intel.com/content/www/us/en/gaming/extreme-memory-profile-xmp.html
2. https://www.amd.com/en/products/processors/technologies/expo.html
3. https://www.asus.com/support/faq/1042256/
4. https://www.amd.com/en/products/processors/desktops/ryzen/7000-series/amd-ryzen-7-7800x3d.html
5. https://www.amd.com/en/products/processors/desktops/ryzen/9000-series/amd-ryzen-7-9800x3d.html
6. https://support.microsoft.com/en-us/windows/experience/enable-virtualization-on-windows
7. https://learn.microsoft.com/en-us/windows/security/operating-system-security/data-protection/bitlocker/recovery-overview
8. https://support.microsoft.com/en-us/windows/security/encryption/find-your-bitlocker-recovery-key
9. https://www.intel.com/content/www/us/en/products/sku/133332/intel-b360-chipset/specifications.html
10. https://www.intel.com/content/www/us/en/products/sku/133284/intel-h370-chipset/specifications.html
11. https://www.intel.com/content/www/us/en/products/sku/201841/intel-b460-chipset/specifications.html
12. https://www.intel.com/content/www/us/en/products/sku/201835/intel-h470-chipset/specifications.html
13. https://www.intel.com/content/www/us/en/products/sku/201834/intel-z490-chipset/specifications.html
14. https://www.intel.com/content/www/us/en/products/sku/190883/intel-core-i59400f-processor-9m-cache-up-to-4-10-ghz/specifications.html
15. https://www.intel.com/content/www/us/en/products/sku/199316/intel-core-i710700-processor-16m-cache-up-to-4-80-ghz/specifications.html
16. https://edc.intel.com/content/www/us/en/design/products/platforms/details/raptor-lake-s/13th-generation-core-processors-datasheet-volume-1-of-2/005/processor-sku-support-matrix/
17. https://edc.intel.com/content/www/us/en/design/products/platforms/details/arrow-lake-s/core-ultra-200s-series-processors-datasheet-volume-1-of-2/processor-sku-support-matrix/
18. https://www.techspot.com/review/2866-ddr5-ram-stock-vs-xmp-expo/
19. https://www.intel.com/content/www/us/en/products/sku/196612/intel-z590-chipset/specifications.html
20. https://www.intel.com/content/www/us/en/products/sku/196612/intel-z590-chipset/compatible.html
21. https://www.intel.com/content/www/us/en/products/sku/125903/intel-z370-chipset/specifications.html
22. https://www.intel.com/content/www/us/en/products/sku/133293/intel-z390-chipset/specifications.html
23. https://www.intel.com/content/www/us/en/products/sku/196645/intel-b560-chipset/specifications.html
24. https://www.intel.com/content/www/us/en/products/sku/196645/intel-b560-chipset/compatible.html
25. https://www.intel.com/content/www/us/en/products/sku/196613/intel-h570-chipset/specifications.html
26. https://www.asus.com/support/faq/1014276/
27. https://www.asus.com/support/faq/1040820/
