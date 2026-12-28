# Intel Core Ultra 200S: BIOS update with microcode {{min}}
::: status Ok,Unknown,Unsupported
# Intel Core Ultra 200S: microcode in the BIOS
:::

## Summary
::: status Problem,Info
::: goal gaming
Your BIOS provides microcode older than {{min}}. Intel's later updates fix faults of Core Ultra 200S, but in an independent test they changed little in games.
:::
::: goal everyday,battery,quiet
Your BIOS provides microcode older than {{min}}. Intel fixed performance problems of Core Ultra 200S with BIOS updates. The last one is mainly about games.
:::
:::
::: status Ok
::: goal gaming
Your BIOS provides microcode {{min}} or newer with Intel's game performance fixes for Core Ultra 200S.
:::
::: goal everyday,battery,quiet
Your BIOS provides microcode {{min}} or newer, so Intel's performance fixes for Core Ultra 200S are in it.
:::
:::
::: status Unknown,Unsupported
We could not read which microcode your BIOS provides. Intel fixed performance problems of Core Ultra 200S with BIOS updates, so check whether there is a newer one for your board.
:::

## Why it matters
::: goal gaming
At launch, Intel Core Ultra 200S (Arrow Lake) processors performed below expectations in many games. Intel found five causes. Most of them are fixed by a current BIOS together with Windows updates up to Windows 11 build 26100.2314 or newer. The last one needs a BIOS with microcode {{min}} and Intel CSME Firmware Kit 19.0.0.1854v2.2 or newer, for which Intel expected another improvement in the single-digit percent range on average over about 35 games [1]. Boards with older BIOS versions miss these fixes.

Tom's Hardware measured less: a Core Ultra 9 285K with all of the fixes was slightly slower in games than before on one board, about 3 %, and 3.7 % faster on another [7]. So do not expect more speed in games from the update.
:::
::: goal everyday,battery,quiet
At launch, Intel Core Ultra 200S (Arrow Lake) processors were slower than planned. heise online reports four problems and says that tasks which use only one core suffered most; current BIOS versions and Windows updates fix most of them [4]. For games, Intel announced one more BIOS with microcode {{min}} that should add a single-digit percentage of frame rate [1][4]. If you do not play, the older fixes matter more to you than the last one. A current BIOS contains all of them.
:::

## How we detected it
We read the processor model and the microcode revision loaded by the BIOS. Model list and minimum revision come from the catalog.

## How to fix
1. Open the support page for your board ({{board}}).
::: include supportPage
::: include recoveryKey 2 3
::: if min
1. Download the newest BIOS that lists microcode {{min}} and CSME firmware 19.0.0.1854v2.2 or newer [1].
:::
::: ifnot min
1. Download the newest BIOS for it [1].
:::
::: include flash
1. Install Windows updates until Windows 11 reports build 26100.2314 or newer (Settings > System > About) [1].

::: include noStart 5 6

## How to check the fix
Run the scan again. The microcode from the BIOS should be {{min}} or newer.

## Sources
1. https://www.tomshardware.com/pc-components/cpus/intels-arrow-lake-performance-fix-is-now-available-another-update-coming-next-month
2. https://learn.microsoft.com/en-us/windows/security/operating-system-security/data-protection/bitlocker/recovery-overview
3. https://support.microsoft.com/en-us/windows/security/encryption/find-your-bitlocker-recovery-key
4. https://www.heise.de/en/news/Intel-Arrow-Lake-Another-round-of-BIOS-updates-follows-10215012.html
5. https://www.asus.com/support/faq/1014276/
6. https://www.asus.com/support/faq/1040820/
7. https://www.tomshardware.com/pc-components/cpus/intels-arrow-lake-fix-doesnt-fix-overall-gaming-performance-or-correct-the-companys-bad-marketing-claims-core-ultra-200s-still-trails-amd-and-previous-gen-chips
