# BIOS older than a year

## Summary
::: variant old
The BIOS of {{board}} is more than a year old. That is not a fault. If Tunero knows of an important fix you are missing, it has its own entry.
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
1. Read the release notes. Update if they fix something relevant for you, using the method in the manual (often a USB stick and the BIOS's flash tool).
::: include recoveryKey 4 5
1. Do not turn the PC off during the update. The BIOS settings may be reset afterwards: turn XMP or EXPO, Secure Boot and TPM back on if needed.
:::
::: if laptop
1. Laptop BIOS updates come from the manufacturer's support app or website, sometimes also through Windows Update. Plug in the charger before updating.
::: include recoveryKey 4 5
:::
:::

## How to check the fix
Run the scan again. The BIOS date should be newer.

## Sources
1. https://www.intel.com/content/www/us/en/support/articles/000102331/processors.html
2. https://www.amd.com/en/resources/support-articles/faqs/PA-410.html
3. https://www.amd.com/en/legal/claims/gaming-details.html
4. https://learn.microsoft.com/en-us/windows/security/operating-system-security/data-protection/bitlocker/recovery-overview
5. https://support.microsoft.com/en-us/windows/security/encryption/find-your-bitlocker-recovery-key
