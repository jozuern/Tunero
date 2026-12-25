# BIOS older than a year
::: status Ok,Unknown,Unsupported
# Age of the BIOS
:::

## Summary
::: variant old
::: status Ok
The BIOS of {{board}} is more than a year old. That is not a fault. If Tunero knows of an important fix you are missing, it has its own entry.
:::
:::
::: variant default
::: status Ok
The BIOS of {{board}} is not older than a year.
:::
::: status Unknown,Info,Problem,Unsupported
We could not read how old the BIOS is.
:::
:::

## Why it matters
An old BIOS is not a fault by itself. Updates bring new processor microcode, compatibility fixes and security fixes. Intel and AMD, for example, deliver fixes for processor stability and for system pauses this way [1][2]. Some updates add support for features such as Smart Access Memory (Resizable BAR) [3]. An update is worth it when the PC crashes, when you install a new processor or memory, or when the release notes name something that concerns you. If the manufacturer stopped releasing updates, there is nothing newer.

## How we detected it
We read the BIOS release date and version from Windows.

## How to fix
::: variant old
::: status Ok,Info
You do not have to do anything. If you want to update:
:::

::: ifnot laptop
1. Open the support page of your {{board}} and compare the newest BIOS version with yours.
::: if supportUrl
   Support page: {{supportUrl}}
:::
1. Read the release notes. Update if they fix something relevant for you.
::: include recoveryKey 4 5
::: include flash
1. The BIOS settings may be reset afterwards: turn XMP or EXPO, Secure Boot and TPM back on if needed.
:::
::: if laptop
1. BIOS updates for laptops come from the maker's support page or its update program, sometimes also through Windows Update.
::: include supportPage
::: include recoveryKey 4 5
1. Plug in the charger before the update, and do not turn the laptop off while it runs.
:::

::: include noStart 6 7
:::

## How to check the fix
Run the scan again. The BIOS date should be newer.

## Sources
1. https://www.intel.com/content/www/us/en/support/articles/000102331/processors.html
2. https://www.amd.com/en/resources/support-articles/faqs/PA-410.html
3. https://www.amd.com/en/legal/claims/gaming-details.html
4. https://learn.microsoft.com/en-us/windows/security/operating-system-security/data-protection/bitlocker/recovery-overview
5. https://support.microsoft.com/en-us/windows/security/encryption/find-your-bitlocker-recovery-key
6. https://www.asus.com/support/faq/1014276/
7. https://www.asus.com/support/faq/1040820/
