# Anti-cheat requirements

## Summary
::: status Problem
An installed anti-cheat ({{antiCheats}}) needs something that is off on this PC: {{missing}}. Its games will not start until it is on.
:::
::: status Info
::: variant sometimes
Everything your games always need is on. In some games, modes or accounts, {{antiCheats}} can also ask for: {{optional}}.
:::
::: variant pawnIo
FACEIT is installed and so is an old version of the sensor driver PawnIO ({{pawnIo}}), which FACEIT blocked. Update or remove the driver before a match.
:::
::: variant boardFirmware
Everything is on, but the BIOS of your {{board}} is from before December 2025. Riot Vanguard blocks some boards until their BIOS is updated.
:::
::: variant baseline
Off or missing on this PC: {{missing}}. Games with strict anti-cheats (Valorant, FACEIT, Battlefield 6) will not start, and Call of Duty locks online modes.
:::
:::
::: status Ok
::: variant none
No kernel anti-cheat found. UEFI boot, Secure Boot and TPM 2.0 are on, the minimum that games with strict anti-cheats require.
:::
::: variant default
Everything the installed anti-cheats ({{antiCheats}}) require is on. The details show every anti-cheat we know, also Valorant's and FACEIT's.
:::
:::
::: status Unknown,Unsupported
We could not read every security feature that anti-cheats check before a game starts. The details show which one is unknown.
:::

## Why it matters
Several current anti-cheats only allow play on PCs with a verified boot chain. If a required feature is missing, the game shows an error and does not start. That is why Tunero never recommends turning these features off for performance, and asks for confirmation before a change that turns them off while a strict anti-cheat is installed. Call of Duty also asks for TPM 2.0 and Secure Boot with UEFI boot [11]: without them, Warzone and Modern Warfare 4 lock every online mode, and Black Ops 7 locks some modes, such as Ranked Play, and can match you separately.

The list in Tunero has a row for every anti-cheat we know, the installed ones first. "Ready" means that everything it always requires is on as far as Windows reports it. The makers can change their requirements at any time.

**Riot Vanguard** (Riot games) requires TPM 2.0 and Secure Boot [2][3]. Depending on the PC it can also ask for memory integrity (HVCI) and IOMMU before a game starts [1]. When Vanguard reports VAN: RESTRICTION, it needs the firmware TPM (Intel PTT or AMD fTPM); a separate TPM module is not enough there [3]. For some players it also asks for a newer Windows, up to build 26100 (24H2) [24].
::: if boardFirmware
In December 2025 Riot described a fault in the firmware of some ASUS, Gigabyte, MSI and ASRock boards: they reported DMA protection as active although the IOMMU was not started correctly. Windows then shows everything as on, and Vanguard still blocks the game until the BIOS is updated [18]. Your BIOS is from {{biosDate}}, before the makers' fixes. Whether your model is affected is in the maker's list, so this is only a note.
:::

**FACEIT** requires UEFI boot, TPM 2.0 and Secure Boot from all players since 25 November 2025 [4]. IOMMU together with virtualization-based security (VBS) is enforced in waves, already for many players and for everyone above 3,000 Elo [4][5]. Some players are also asked to turn on memory integrity [6].

**EA Javelin** can require Secure Boot in some EA games. EA introduced configurable Secure Boot requirements starting with Battlefield 2042, and Battlefield 6 requires Secure Boot and TPM 2.0 [7][8]. EA's help page names EA SPORTS FC and games with Javelin as games that require Secure Boot on Windows 11 [25].
::: if unverified_javelin
The service name we use to detect Javelin is not confirmed yet, so this entry is marked as not verified.
:::

**Easy Anti-Cheat** has no fixed requirements. Each game's developer can require Secure Boot, TPM, IOMMU or memory integrity for some modes, some accounts or all players [9][10]. On Windows Insider and Beta builds, games that use it through Epic Online Services require Secure Boot, TPM and memory integrity [10].

**BattlEye** asks for none of these features, but one can stop it: with **Kernel-mode Hardware-enforced Stack Protection** on, Windows 11 refuses to load its driver, and the game reports "Driver Load Error (1275)". BattlEye's maker says to turn this one feature off under **Core isolation** in Windows Security and to restart [23]. It protects Windows against a kind of attack on drivers, so turn it off only if you play a game with BattlEye.
::: if pawnIo
**PawnIO** is a driver that programs such as Fan Control and Tunero's sensors use. FACEIT refused to run beside it. Its developer says that version 2.1.0 should fix this, and closed the report as solved in February 2026 [17]. FACEIT can change that with any update.
:::

## How we detected it
We read the firmware type (UEFI or legacy), the Secure Boot state, the TPM version, the state of virtualization-based security and memory integrity (`Win32_DeviceGuard`) [14], the IOMMU (the DMA protection that Windows reports for virtualization-based security [14], and the table in which the firmware lists its IOMMUs [19]) and the system disk's partition style. Installed anti-cheats are recognized by their service and driver registration, so Vanguard is also found in on-demand mode. Without DMA protection and without that table, Windows has no IOMMU to use: on a processor that has one, it is then off in the BIOS or the board does not offer it. In a virtual machine and for other processors it stays "unknown", which is not a problem. When Windows cannot report the state of virtualization-based security, memory integrity counts as unknown, not as off. The same goes for the anti-cheats when the installed software could not be read.

## How to fix
::: if boardFirmware
**Board BIOS:** only if Vanguard shows a restriction, or if you want to be on the safe side: install the newest BIOS from the support page of your {{board}}. Afterwards check that IOMMU, Secure Boot and TPM are still on, as Riot advises for IOMMU [20].
::: if supportUrl

Support page: {{supportUrl}}
:::
:::
::: if pawnIo
1. **PawnIO:** update it to 2.1.0 or newer on the **Updates and new apps** page, or remove it under Settings > Apps > Installed apps, then restart. Start FACEIT's anti-cheat once before a match to see whether it accepts the driver [17]. The steps below are only for missing security features.
:::
::: status Ok
Nothing to do.
:::
::: variant sometimes
Everything your games always need is on. Turn this on only if a game asks for it: **{{optional}}**.
:::
::: if missing
::: if missingOne
One thing is missing on this PC: **{{missing}}**. Leave everything else as it is.
:::
::: ifnot missingOne
Missing on this PC: **{{missing}}**. Leave everything else as it is.
:::
::: if optional
Some games, modes or accounts also ask for {{optional}}. Turn that on only if a game asks for it.
:::
:::
::: if unread
Windows did not tell us the state of: **{{unread}}**. Look first, before you change anything.
:::
::: status Unknown
::: ifnot missing
::: ifnot unread
UEFI boot, Secure Boot and TPM 2.0 are on. We could not read which anti-cheats are installed, so we do not know whether one asks for more.
:::
:::
:::
::: if biosStep
::: include recoveryKey 15 16
::: if missing_uefi
::: if mbr
1. **UEFI and GPT:** back up your files now: the next command changes how the system drive is divided. In a command prompt run as administrator, check the drive with `mbr2gpt /validate /allowFullOS` and then convert it with `mbr2gpt /convert /allowFullOS`. If the drive is encrypted, its protection must be paused for this. After that, Windows only starts with CSM off [12]: that is one of the next steps.
:::
:::
::: include openBios
:::
::: if missing_uefi
1. **UEFI:** in the BIOS, disable **CSM** (legacy boot) so the PC starts in pure UEFI mode.
::: include menuPath Csm
:::
::: if unread_uefi
1. **UEFI (could not be read):** press Win+R and run `msinfo32`. "BIOS Mode" should say "UEFI".
:::
::: if missing_secureBoot
1. **Secure Boot:** in the BIOS boot or security page, set Secure Boot to **Enabled** (on ASUS boards: OS Type **Windows UEFI mode**). Some boards need "Install default Secure Boot keys" first.
::: include menuPath SecureBoot
:::
::: if unread_secureBoot
1. **Secure Boot (could not be read):** press Win+R and run `msinfo32`. "Secure Boot State" should say "On". If it is off, turn it on in the BIOS boot or security page.
::: include menuPath SecureBoot
:::
::: if missing_tpm2
1. **TPM 2.0:** enable **Intel PTT** or **AMD fTPM** in the BIOS, often under "Security" or "Trusted Computing" [5].
::: include menuPath Tpm
:::
::: if unread_tpm2
1. **TPM 2.0 (could not be read):** press Win+R and run `tpm.msc`. It should say that the TPM is ready for use and name specification version 2.0. If not, enable **Intel PTT** or **AMD fTPM** in the BIOS [5].
::: include menuPath Tpm
:::
::: if virtualizationStep
1. **Virtualization:** enable **Intel Virtualization Technology (VT-x)** or **SVM Mode** (AMD) in the BIOS. Memory integrity and VBS need it [6][13].
::: include menuPath Virtualization
:::
::: if missing_iommu
1. **IOMMU:** enable **VT-d** (Intel), **IOMMU** or **AMD-Vi** (AMD) in the BIOS [5].
::: include menuPath Iommu
:::
::: if missing_hvci
1. **Memory integrity and VBS:** Windows Security > Device security > **Core isolation details** > **Memory integrity**, then restart [13][14]. Memory integrity is a VBS feature, so this also turns on VBS [14]. Some drivers are not compatible with memory integrity and can cause errors or, rarely, a blue screen [14].
:::
::: if unread_hvci
If a game asks for **memory integrity**: Windows did not tell us whether it is on. **Core isolation details** under Windows Security > Device security shows it [13].
:::
::: if unread_iommu
If a game asks for **IOMMU**: Windows does not say for sure whether it is on. In the BIOS, it is called **VT-d** (Intel), **IOMMU** or **AMD-Vi** (AMD) and has to be enabled [5].
::: if menuIommu

On your {{board}}: **{{menuIommu}}**.
:::
:::
::: if biosStep

::: include noStart 21 22
:::

## How to check the fix
Run the scan again. Each required item should show "Yes" or "Running", TPM should show 2.0 and IOMMU "Available" ("Unknown" is not a problem there). The anti-cheat's own error code page lists the exact requirement it checks.

## Sources
1. https://support.riotgames.com/riot/performance/vanguard-security-requirements
2. https://support.riotgames.com/en-us/riot/client/error-van-9003/
3. https://support.riotgames.com/en-us/riot/client/enable-tpm-20
4. https://support.faceit.com/hc/en-us/articles/23117375791772-How-can-I-check-if-I-need-to-make-any-changes-to-my-PC-before-using-the-FACEIT-Anti-Cheat
5. https://support.faceit.com/hc/en-us/articles/23117181142556-Windows-Security-Requirements-FAQ
6. https://support.faceit.com/hc/en-us/articles/22851956652956-Known-issues-with-Anti-Cheat-Requirements
7. https://www.ea.com/games/battlefield/battlefield-6/news/secure-boot-information
8. https://www.ea.com/news/ea-javelin-anticheat-2026-update
9. https://www.easy.ac/support/articles/additional-security-requirements
10. https://dev.epicgames.com/docs/epic-online-services/trust-and-safety/anti-cheat-interfaces/anti-cheat-interfaces
11. https://support.activision.com/articles/trusted-platform-module-and-secure-boot
12. https://learn.microsoft.com/en-us/windows/deployment/mbr-to-gpt
13. https://support.microsoft.com/en-us/windows/security/windows-security/device-security-in-the-windows-security-app
14. https://learn.microsoft.com/en-us/windows/security/hardware-security/enable-virtualization-based-protection-of-code-integrity
15. https://learn.microsoft.com/en-us/windows/security/operating-system-security/data-protection/bitlocker/recovery-overview
16. https://support.microsoft.com/en-us/windows/security/encryption/find-your-bitlocker-recovery-key
17. https://github.com/namazso/PawnIO.Setup/issues/1
18. https://www.riotgames.com/en/news/vanguard-security-update-motherboard
19. https://docs.kernel.org/arch/x86/iommu.html
20. https://support.riotgames.com/en-us/riot/support-tools/enabling-iommu
21. https://www.asus.com/support/faq/1014276/
22. https://www.asus.com/support/faq/1040820/
23. https://www.battleye.com/support/faq/
24. https://support.riotgames.com/en-us/riot/penalties/error-van-restriction
25. https://help.ea.com/en/articles/technical-issues/secure-boot/
