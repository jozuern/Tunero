# Notes from real hardware

What read-only checks on one gaming PC confirmed about the values Tunero reads: Intel Core i7-9700K, ASUS ROG Strix Z390-F, NVIDIA RTX 2070, Windows 11 26H2 build 26300.9550, 9 October 2026. Nothing was applied or undone on this PC; apply and undo are tested in a VM ([vm-test-plan.md](vm-test-plan.md)).

## Platform and firmware

- **Insider detection:** `WindowsSelfHost\Applicability` holds only WNS/UI values on a release build, with no `BranchName` and no `EnablePreviewBuilds`, so the PC counts as "not Insider", which is correct.
- **Microcode:** `Update Revision` and `Previous Update Revision` are 4-byte REG_BINARY values on this build (`F8 00 00 00` = 0xF8), not the 8-byte MSR copy; the parser handles both layouts. `Firmware Record Version` (DWORD, 248 = 0xF8) is the revision the BIOS loaded. `Preferred Record Version` (222) appears to be the revision inside Windows' microcode package.
- **PCIe properties:** `DEVPKEY_PciDevice_CurrentLinkSpeed/Width` = pid 9/10 and `MaxLinkSpeed/Width` = pid 11/12 are confirmed. RTX 2070 at idle: Gen 1 x16, max Gen 3 x16. The Z390 CPU root port (8086:1901) exposes no link properties, so on this board the slot maximum is unknown and a reduced width cannot be classified as "slot limited" or "trained down".
- **ReBAR:** the largest memory BAR of the RTX 2070 is 256 MB, and the catalog marks the card as unsupported: the app reports "Not supported" with no BIOS advice.
- **RAM:** `ConfiguredClockSpeed` 3200 on both CMW32GX4M2E3200C16, locators `ChannelA-DIMM2` / `ChannelB-DIMM2`: XMP on, dual channel.
- **MDM:** unmanaged PCs carry built-in `Enrollments` entries ("Deploy/Cloud/Local Authority", types 28/30/31, state 1). Only EnrollmentType 6 or 13 counts as MDM.
- `ProductName` in the registry still reads "Windows 10 Pro" on Windows 11. The UI never shows it.

## Storage, displays and games

- **Game libraries:** `E:\SteamLibrary` and the Xbox `.GamingRoot` on E: are on a WD20EZAZ (SMR hard disk). With games in the library the hard disk check reports a problem; without any it only informs (2026-12-23), here about the OBS recording folder on the same disk.
- **Displays:** the AOC 27G1G4 runs at 1920x1080 and 144 Hz, which is OK. Its EDID preferred timing is 60 Hz and its range limit 48 to 144 Hz.
- **Cleanup sizes:** the shader caches are 34.5 GB on this PC, which is why they are never preselected.

## Tweak detection

- Many tweaks were already set on this PC by an earlier tool (telemetry, activity history, Widgets, background apps, Game DVR, mouse acceleration, file extensions, classic context menu, fast startup and hibernation off, SysMain disabled). The app shows them as set without Undo, because it did not make those changes and does not know the original values.
- `visual.bestPerformance` showed "Partly on" (now "Partly applied"): some of its values match, others do not.
- The page file is set manually, so "Page file managed by Windows" is recommended.
- Without administrator rights, reading memory compression fails (the WMI class behind `Get-MMAgent`; the tweak shows as not supported), `bcdedit /enum` fails (boot configuration tweaks show as unknown), and System Protection reads as unknown on the Changes page.

## Drivers, startup and health

- **NVAPI driver settings:** driver 617.42 accepts the 12320-byte `NVDRS_SETTING_V1` that every public nvapi.h defines and rejects a 12328-byte variant with status -9. The global profile has no own values for the settings read (status -160, driver defaults).
- **VRR:** NVAPI reports "VRR not possible" for the AOC 27G1G4 although its EDID range (48 to 144 Hz, continuous frequency) looks like a FreeSync panel. The app reports this as information with the usual causes (monitor menu setting, connection), not as a problem.
- **G-SYNC bits (RTX 5080, driver 621.47, 23 December 2026):** with G-SYNC on for full screen games, NVAPI reports the display as "possible" and "in VRR mode" on the desktop; "active" and "requested" follow only while a full screen game runs. While the screens are asleep every bit reads 0, for a monitor that can do it as well: Tunero asks Windows for the state of the screens and then says "unknown". A game's exe gives the same driver profile by its full path and by its name.
- **Startup scan:** all 46 automatic services resolved to existing files.
- **Signatures:** ntoskrnl.exe and tcpip.sys verify as embedded signatures, notepad.exe through the Windows catalog; a non-executable file reports "not signed".
- **Health counters:** `% Performance Limit` reads 100 at idle and `% Processor Performance` about 127 (boost), as expected. Drive reliability counters and processor sensor values need administrator rights; without them the app says so.
- **Single-file runtime:** a published build restarts once and loads the WPF native libraries from `%LocalAppData%\Tunero\runtime` (elevated: `%ProgramData%\Tunero\runtime`) instead of `%TEMP%\.net`. The exe's own imports are KnownDLLs or API sets, and its load configuration limits delay-loaded DLLs to System32.

## A second PC (December 2026)

Ryzen 7 9850X3D, ASUS ROG STRIX B850-F, GeForce RTX 5080, Windows 11 26H2 build 26300.10253, read only and without administrator rights.

- **NVMe health log:** `IOCTL_STORAGE_QUERY_PROPERTY` with log page 2 answers on a physical drive opened without any access right. The SATA hard disk is not asked.
- **IOMMU:** the ACPI table list holds IVRS and no DMAR, and `Win32_DeviceGuard` lists DMA protection: both agree. No PC with the IOMMU off was at hand.
- **Usable memory:** 31.1 of 32 GB with a graphics card and no display on the processor's graphics.
- **PCIe:** the root port of this board exposes no link properties either, so the slot maximum is unknown; the card reported PCIe 5.0 x16 while the desktop was in use.
- **EDID:** the DELL P2417H (60 Hz) lists 75 Hz at 1280x1024 and a range up to 76 Hz. A higher rate at a lower resolution therefore only counts from 100 Hz on.
- **Color format:** both monitors report RGB with 8 bits. Whether the value follows a driver set to YCbCr 4:2:2 is not checked, so it is only shown.

## Not checked on hardware

No such devices here: Wi-Fi band detection (adapter disconnected), AGESA string and AM4 fTPM rule (Intel PC), AMD chipset and Adrenalin items, Intel APO and DTT service names, laptop-only checks (power mode on battery, hybrid graphics, embedded DisplayPort panels), FACEIT and Javelin service names (`verified: false` in the catalog where no vendor page names them).
