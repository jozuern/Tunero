# Resizable BAR

## Summary
::: variant off
::: status Problem
{{gpu}} supports Resizable BAR, but it is off. Turn on Above 4G Decoding and Resizable BAR in the BIOS.
:::
:::
::: variant laptop
Resizable BAR is off for {{gpu}}. In laptops, support depends on the model and comes with the maker's firmware; there is no setting to change.
:::
::: variant active
::: status Ok
Resizable BAR is active for {{gpu}}: the processor can access all of the video memory at once.
:::
:::
::: variant unsupported
::: status Unsupported
{{gpu}} does not support Resizable BAR. Nothing to change. No BIOS setting can add it.
:::
:::
::: variant platform
Resizable BAR is off for {{gpu}}. This processor is older than the platforms NVIDIA and AMD name for it (Intel Core 10th generation, Ryzen 3000) or not known.
:::
::: variant unknownGpu
::: status Unknown
We do not know {{gpu}} yet, so we cannot say whether it supports Resizable BAR. The maker's data sheet says it.
:::
:::
::: variant unknownState
::: status Unknown
{{gpu}} supports Resizable BAR, but Windows does not tell us whether it is on. The NVIDIA Control Panel, if it is installed, shows it under System Information.
:::
:::
::: variant default
We could not check whether Resizable BAR is on.
:::

## Why it matters
Without Resizable BAR, the processor sees the video memory through a window that is usually 256 MB [3]. With it, Windows enlarges that window at startup so it covers the whole video memory [3]. NVIDIA enables it only in games where its tests show a gain, from a few percent up to 12 %, and some games run slower with it [1]. Intel says Arc cards need it for a good experience: without it, frame time spikes get larger, although the cards still work [4][5]. Measured, the gain differs by maker: an Intel Arc A770 reached only 77 % of its performance without it at 1080p and 76 % at 1440p in TechPowerUp's test [11]; on AMD, Club386 measured 1 to 17.5 % more in five recent games (most in Atomic Heart), but between 4 % less and 3.5 % more in five older ones [12]; on an NVIDIA RTX 3080, TechSpot measured no gain at 1080p and 1 to 2 % at 1440p and 4K across its games [13]. Support needs a recent graphics card (NVIDIA RTX 30 series and newer [1], AMD Radeon RX 5000 series and newer [7], Intel Arc), UEFI boot and a BIOS setting [6]. For Smart Access Memory, AMD names a Ryzen 3000 or newer processor on a 500 series board or newer [7].
::: variant unsupported
Older cards like the GeForce RTX 20 series do not support it, so the setting would have no effect.
:::
::: variant laptop
In laptops, Resizable BAR support depends on the model; only the laptop maker can add it with a firmware update [1][2].
:::
::: variant platform
NVIDIA lists Intel Core 10th and 11th generation processors with their chipsets as supported [1], and AMD names Ryzen 3000 and newer [7]. Some board makers added it to older platforms with unofficial BIOS updates, and NVIDIA notes that results may vary there [1].
:::

## How we detected it
We read the size of the graphics card's memory windows (PCI memory resources) through the Windows configuration manager. A window larger than 256 MB means Resizable BAR is active. Whether the card supports it comes from the catalog's GPU table. We also check UEFI boot and the system disk's partition style.

## How to fix
::: variant off
::: include recoveryKey 9 10
::: if mbr
1. **Back up your files now:** the next command changes how the system drive is divided. It uses MBR, and turning off CSM (legacy boot) would make Windows unbootable. In a command prompt run as administrator, check the drive with `mbr2gpt /validate /allowFullOS` and convert it with `mbr2gpt /convert /allowFullOS`, then switch the firmware to UEFI. If the drive is encrypted, its protection must be paused for this [8].
:::
::: if cardUpdate
1. Your card may need an update of its own firmware (VBIOS) first [1]. NVIDIA's update tool page and the card maker's support page have it [2].
:::
::: include openBios
::: if menuPath
1. On your {{board}}: **{{menuPath}}**.
::: if menuUnverified
   This path is not yet checked against the manual for your board. Menu names differ between boards and BIOS versions, so search for the setting by name if the path does not match.
:::
:::
::: ifnot menuPath
1. Enable **Above 4G Decoding** and **Re-Size BAR Support**. Some boards call it Smart Access Memory or Clever Access Memory (ASRock: C.A.M.) [6].
:::
1. Only if the BIOS has no such setting: update it to a version with Resizable BAR support and look again. If the board maker offers no such version, the platform does not support it.
::: include supportPage
1. Make sure **CSM** is disabled (pure UEFI boot) and the Windows disk uses GPT [2][6].
1. Update the graphics driver.

::: include noStart 14 15
:::
::: variant platform
Look on your board maker's support page for a BIOS version that lists Resizable BAR (or Above 4G Decoding and Re-Size BAR) for your processor. If there is none, the platform cannot use it; nothing else needs to change.
::: if supportUrl

Support page: {{supportUrl}}
:::
:::
::: variant laptop,active,unsupported,unknownGpu,unknownState
Nothing to do.
:::

## How to check the fix
Run the scan again. The largest memory window should match the video memory size. NVIDIA Control Panel > System Information also shows "Resizable BAR: Yes" [2].

## Sources
1. https://www.nvidia.com/en-us/geforce/news/geforce-rtx-30-series-resizable-bar-support/
2. https://nvidia.custhelp.com/app/answers/detail/a_id/5165/~/nvidia-resizable-bar-firmware-update-tool
3. https://learn.microsoft.com/en-us/windows-hardware/drivers/display/resizable-bar-support
4. https://game.intel.com/stories/intel-arc-graphics-resizable-bar/
5. https://www.intel.com/content/www/us/en/support/articles/000092416/graphics.html
6. https://www.intel.com/content/www/us/en/support/articles/000090831/graphics.html
7. https://www.amd.com/en/legal/claims/gaming-details.html
8. https://learn.microsoft.com/en-us/windows/deployment/mbr-to-gpt
9. https://learn.microsoft.com/en-us/windows/security/operating-system-security/data-protection/bitlocker/recovery-overview
10. https://support.microsoft.com/en-us/windows/security/encryption/find-your-bitlocker-recovery-key
11. https://thinkcomputers.org/intel-arc-a7-gpus-become-useless-without-resizable-bar/
12. https://www.club386.com/?p=145731
13. https://www.techspot.com/review/2234-nvidia-resizable-bar/
14. https://www.asus.com/support/faq/1014276/
15. https://www.asus.com/support/faq/1040820/
