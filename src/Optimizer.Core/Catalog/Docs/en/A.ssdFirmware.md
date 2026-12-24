# SSD firmware

## Summary
::: status Problem
{{disk}} with firmware {{firmware}}: {{short_en}} Back up your data, then update it.
:::
::: status Info
{{disk}} with firmware {{firmware}}: {{short_en}} A newer version fixes it.
:::
::: status Ok
{{disk}} runs firmware {{firmware}}. It is not on our list of versions with a known fault.
:::
::: status Unknown,Unsupported
We could not read which firmware your SSD runs. The drive maker's tool shows it.
:::

## Why it matters
The firmware is the program inside the drive. A fault in it can make a healthy drive slow, crash Windows or lose data, and no Windows setting changes that. Samsung, for example, confirmed that version 3B2QGXA7 of the 980 PRO can fail and that its update prevents that but does not bring back a drive that already failed [2].
::: status Problem,Info
What is known about your version:

{{faults_en}}
::: if derived
The maker names the version with the fix, not the versions with the fault. We conclude from its list of releases that yours is one of them, so take this as a note.
:::
::: if optional
The maker calls this update optional.
:::
:::

## How we detected it
We read the model and the firmware version of each drive from Windows [1] and compare them with a list of firmware versions whose fault the maker confirmed. Only an exact match counts. PC makers sell the same drives with firmware numbers of their own, and those are not on the list.
::: if listDate
We last checked the list on {{listDate}}.
:::
::: status Problem,Info
Where this fault is described:

{{faultSources}}
:::

## How to fix
::: status Problem,Info
1. Back up the files on this drive first. A firmware update normally keeps them, but if it goes wrong they are gone.
2. Install **{{tool}}** from the drive maker: {{toolUrl}}
3. Let it update the firmware to {{target}} or newer. Plug in a laptop, and do not turn the PC off while it runs.
4. Restart the PC.

If the tool finds no update, the drive may come from a PC maker. Then look for it on the support page of the PC.
:::
::: status Ok,Unknown,Unsupported
No action needed.
:::

## How to check the fix
Run the scan again.
::: if target
The firmware version should be {{target}} or newer.
:::

## Sources
1. https://learn.microsoft.com/en-us/windows-hardware/drivers/storage/msft-physicaldisk
2. https://www.pugetsystems.com/support/guides/critical-samsung-ssd-firmware-update/
