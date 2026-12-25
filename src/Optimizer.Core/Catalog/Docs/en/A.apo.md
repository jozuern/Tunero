# Intel Application Optimization (APO)

## Summary
::: variant dttFound
::: status Ok
{{cpu}} supports Intel APO, and its driver is probably installed. It can speed up the games on Intel's list. Nothing to do.
:::
:::
::: variant dttNotFound
{{cpu}} supports Intel APO, which can speed up the games on Intel's list. We did not find the driver it needs. The maker of your board or laptop offers it.
:::
::: variant default
We could not check whether this processor supports Intel APO.
:::

## Why it matters
Intel APO directs the resources and thread scheduling of supported games in real time, which can include giving a game fewer cores than the processor has [1]. Intel publishes a list of supported games and says APO may improve their performance; it works only for the titles on that list [1]. Intel names verified processors, for example Core i5-14600K, i7-14700K, i9-14900K, Core Ultra 200S K models and some mobile HX and H models; other 12th gen and newer processors get only limited support [1]. APO runs as part of the Intel Dynamic Tuning Technology (DTT) driver, which comes from the PC or mainboard maker [1].
::: variant dttFound
We found services that look like the Intel Dynamic Tuning Technology driver's. Their names come from our own list, which is not confirmed on real hardware yet, so the driver is probably installed, but not certainly.
:::
::: variant dttNotFound
We did not find the Intel Dynamic Tuning Technology services we look for. That does not prove the driver is missing: it may use a name we do not know.
:::

## How we detected it
We match the processor name with the list of verified models and look for the Dynamic Tuning services. Whether APO is active cannot be read reliably.

## How to fix
::: variant dttFound
Nothing to do. If you want to see the supported games or switch APO per game, install the **Intel Application Optimization** app from the Intel Download Center [1].
:::
::: variant dttNotFound
1. Look at Intel's list of supported games first [1]. If you play none of them, you can stop here.
::: ifnot laptop
2. Install the **Intel Dynamic Tuning Technology** driver from the support page of your mainboard ({{board}}). It is board specific, so it does not come from Intel directly [1].
:::
::: if laptop
2. Install the **Intel Dynamic Tuning Technology** driver from the laptop maker's support page or program. It is specific to the device, so it does not come from Intel directly [1].
::: include supportPage
::: include laptopApp
:::
3. If APO does not work afterwards, check that Intel Dynamic Tuning Technology or Intel Platform Innovation Framework (IPF) is enabled in the BIOS. On most systems IPF is on by default [1].
4. Optional: the **Intel Application Optimization** app from the Intel Download Center shows the supported games and turns APO on or off per game [1].
:::

## How to check the fix
The APO app lists the supported games and shows whether APO is active.

## Sources
1. https://www.intel.com/content/www/us/en/support/articles/000095419/processors.html
