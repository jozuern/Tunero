# Known driver and BIOS faults

## Summary
::: status Problem,Info
::: variant driver
Driver {{version}}: {{short_en}} Fixed in {{target}} and newer.
:::
::: variant bios
BIOS {{version}}: {{short_en}} Fixed in {{target}} and newer.
:::
:::
::: status Ok
::: variant driver
Driver {{version}} of {{part}} is not on our list of versions with a known fault.
:::
::: variant bios
BIOS {{version}} is not on our list of versions with a known fault.
:::
:::
::: status Unsupported
We do not know which AMD release the driver of {{part}} belongs to, so we cannot compare it with our list of known faults.
:::
::: status Unknown
We could not read the version of your graphics driver, so we cannot compare it with our list of known faults.
:::

## Why it matters
The newest driver is not always the best one. Now and then a release brings a fault that costs speed, crashes games or wears out the SSD, and the maker fixes it some weeks later. NVIDIA, for example, fixed a driver that kept writing to a log file on the system drive [2], and AMD a driver that kept writing to the SSD while the PC was idle [3]. In 2025, ASUS found stutter on some ROG notebooks that came from the BIOS [4]. No Windows setting helps against such a fault, only another version.
::: status Problem,Info
What is known about your version:

{{faults_en}}
::: if derived
The maker confirmed the fault but does not say exactly which versions have it, or which one fixes it for your card. We conclude that from the order of releases, so take this as a note.
:::
:::

## How we detected it
::: variant driver,default
We read the driver version from Windows [1] and compare it with a list of faults that NVIDIA or AMD confirmed and fixed. For AMD, the list translates the number Windows shows into the release (for example 26.10.2), as far as AMD's release notes name it.
:::
::: variant bios
We read the BIOS version from Windows and compare it with a list of faults the maker confirmed and fixed.
:::
The list comes with Tunero: a fault found later is missing until the next version. Faults of single games are left out.
::: if listDate
We last checked the list on {{listDate}}.
:::
::: status Problem,Info
Where this fault is described:

{{faultSources}}
:::

## How to fix
::: status Problem,Info
::: variant driver
1. Download version {{target}} or a newer one from the maker: {{download}}
2. Install it and restart the PC.
::: if other
   The fault itself was fixed in {{fixed}}. We name a later version because that one was a beta or had a fault of its own.
:::
::: if nvidia
3. If a newer driver causes new problems, go back to the last version that worked: remove the NVIDIA graphics driver under **Settings > Apps > Installed apps** and install the older version from the maker. NVIDIA advises against **Roll Back Driver** in Device Manager, because it does not reliably restore all files [2].
:::
::: ifnot nvidia
3. If a newer driver causes new problems, go back to the last version that worked: Device Manager > Display adapters > your card > Driver > **Roll Back Driver**.
:::

On a laptop, the maker's support page may offer the driver that fits better.
:::
::: variant bios
::: include recoveryKey 5 6
1. Download BIOS {{target}} or a newer one for your exact model from the maker's support page: {{download}}
1. Plug in the charger, start the update and do not turn the PC off while it runs.

::: include noStart 7 8
:::
:::
::: status Ok,Unknown,Unsupported
Nothing to do.
:::

## How to check the fix
Run the scan again.
::: if target
The version should be {{target}} or newer.
:::

## Sources
1. https://learn.microsoft.com/en-us/windows/win32/cimwin32prov/win32-videocontroller
2. https://us.download.nvidia.com/Windows/621.40/621.40-geforce-win11-x64-release-notes.pdf
3. https://www.amd.com/en/resources/support-articles/release-notes/RN-RAD-WIN-26-11-1.html
4. https://www.tomshardware.com/laptops/asus-ships-beta-bios-to-fix-stuttering-rog-laptops
5. https://learn.microsoft.com/en-us/windows/security/operating-system-security/data-protection/bitlocker/recovery-overview
6. https://support.microsoft.com/en-us/windows/security/encryption/find-your-bitlocker-recovery-key
7. https://www.asus.com/support/faq/1014276/
8. https://www.asus.com/support/faq/1040820/
