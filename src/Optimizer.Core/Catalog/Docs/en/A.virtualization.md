# Hardware virtualization off in the BIOS
::: status Ok,Unknown,Unsupported
# Hardware virtualization
:::

## Summary
::: variant antiCheat
::: status Problem
Hardware virtualization is off in the BIOS. Memory integrity and VBS need it, and installed anti-cheats can ask for either ({{antiCheats}}), so games may refuse to start.
:::
:::
::: variant off
Hardware virtualization (Intel VT-x or AMD-V) is off in the BIOS. Memory integrity, Linux on Windows (WSL) and virtual machines need it.
:::
::: variant default
::: status Ok
Hardware virtualization is on. Memory integrity and some anti-cheats need it.
:::
::: status Unsupported
Windows reports that this processor has no hardware virtualization. Memory integrity cannot run without it.
:::
::: status Unknown,Info,Problem
We could not read whether hardware virtualization is on. You only need it for memory integrity, some anti-cheats, Linux on Windows (WSL) and virtual machines.
:::
:::

## Why it matters
Memory integrity (core isolation) is a feature of virtualization-based security (VBS) and runs in an isolated environment that Windows creates with hardware virtualization [8]. To use it, virtualization must be enabled in the UEFI or BIOS [1]. Some anti-cheats check these features: Riot Vanguard can ask for memory integrity depending on the PC [2], and FACEIT requires VBS together with IOMMU, rolled out in waves, and asks some players to turn on memory integrity [3][7]. Virtualization also lets Windows run other operating systems, such as Linux [4].

Turning virtualization on in the BIOS does not change game performance by itself. Whether you then turn memory integrity on is a separate choice.

## How we detected it
We read from Windows (WMI) whether the processor supports virtualization (`Win32_Processor.VMMonitorModeExtensions`), whether the firmware turned it on (`VirtualizationFirmwareEnabled`) [5] and whether a hypervisor is present (`Win32_ComputerSystem.HypervisorPresent`) [6]. On some PCs the processor values read as off while the Windows hypervisor runs, so a running hypervisor counts as "on".

## How to fix
::: include recoveryKey 9 10
1. Restart into the BIOS: **Settings > System > Recovery**, next to **Advanced startup** select **Restart now**, then **Troubleshoot > Advanced options > UEFI Firmware Settings** (on some versions "UEFI Settings") **> Restart** [4].
::: if biosRestart
   **Restart into the BIOS** on the **Fix a problem** page in Tunero goes there directly.
:::
::: if biosKey
   On this PC, pressing **{{biosKey}}** during the start opens it too.
:::
::: ifnot biosKey
   Many PCs also open it when you press **Del** or **F2** during the start.
:::
::: if intel
1. Turn on **Intel Virtualization Technology (VT-x)**, on some boards called **Intel (VMX) Virtualization Technology**, usually on the CPU or Advanced page [4].
::: include menuPath Virtualization
:::
::: ifnot intel
1. Turn on **AMD Virtualization (AMD-V)** [4]. Many boards call it **SVM Mode** [7]; search for "SVM" or "virtualization" if the menu differs.
::: include menuPath Virtualization
:::
1. Save and exit (usually **F10**).

::: include noStart 11 12

## How to check the fix
Run the scan again. "Virtualization (Intel VT-x or AMD-V) on" should show "Yes".

## Sources
1. https://support.microsoft.com/en-us/windows/security/windows-security/device-security-in-the-windows-security-app
2. https://support.riotgames.com/riot/performance/vanguard-security-requirements
3. https://support.faceit.com/hc/en-us/articles/23117181142556-Windows-Security-Requirements-FAQ
4. https://support.microsoft.com/en-us/windows/experience/enable-virtualization-on-windows
5. https://learn.microsoft.com/en-us/windows/win32/cimwin32prov/win32-processor
6. https://learn.microsoft.com/en-us/windows/win32/cimwin32prov/win32-computersystem
7. https://support.faceit.com/hc/en-us/articles/22851956652956-Known-issues-with-Anti-Cheat-Requirements
8. https://learn.microsoft.com/en-us/windows/security/hardware-security/enable-virtualization-based-protection-of-code-integrity
9. https://learn.microsoft.com/en-us/windows/security/operating-system-security/data-protection/bitlocker/recovery-overview
10. https://support.microsoft.com/en-us/windows/security/encryption/find-your-bitlocker-recovery-key
11. https://www.asus.com/support/faq/1014276/
12. https://www.asus.com/support/faq/1040820/
