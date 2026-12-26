# Hardware-Virtualisierung im BIOS aus
::: status Ok,Unknown,Unsupported
# Hardware-Virtualisierung
:::

## Zusammenfassung
::: variant antiCheat
::: status Problem
Die Hardware-Virtualisierung ist im BIOS aus. Speicherintegrität und VBS brauchen sie, und installierte Anti-Cheats können eines davon verlangen ({{antiCheats}}). Spiele starten dann womöglich nicht.
:::
:::
::: variant off
Die Hardware-Virtualisierung (Intel VT-x oder AMD-V) ist im BIOS ausgeschaltet. Speicherintegrität, Linux unter Windows (WSL) und virtuelle Maschinen brauchen sie.
:::
::: variant default
::: status Ok
Die Hardware-Virtualisierung ist an. Speicherintegrität und manche Anti-Cheats brauchen sie.
:::
::: status Unsupported
Laut Windows hat dieser Prozessor keine Hardware-Virtualisierung. Ohne sie läuft die Speicherintegrität nicht.
:::
::: status Unknown,Info,Problem
Wir konnten nicht lesen, ob die Hardware-Virtualisierung an ist. Du brauchst sie nur für Speicherintegrität, manche Anti-Cheats, Linux unter Windows (WSL) und virtuelle Maschinen.
:::
:::

## Warum das wichtig ist
Die Speicherintegrität (Kernisolierung) gehört zur virtualisierungsbasierten Sicherheit (VBS). Sie läuft in einer abgeschotteten Umgebung, die Windows mit Hardware-Virtualisierung aufbaut [8]. Dafür muss die Virtualisierung im UEFI oder BIOS eingeschaltet sein [1]. Manche Anti-Cheats prüfen diese Funktionen: Riot Vanguard kann je nach PC die Speicherintegrität verlangen [2]. FACEIT verlangt VBS zusammen mit IOMMU, schrittweise in Wellen, und bittet manche Spieler, die Speicherintegrität einzuschalten [3][7]. Außerdem kann Windows mit Virtualisierung andere Betriebssysteme ausführen, etwa Linux [4].

Die Virtualisierung im BIOS einzuschalten ändert die Spieleleistung für sich allein nicht. Ob du danach die Speicherintegrität einschaltest, entscheidest du separat.

## Wie wir es erkennen
Wir lesen aus Windows (WMI) aus, ob der Prozessor Virtualisierung unterstützt (`Win32_Processor.VMMonitorModeExtensions`), ob die Firmware sie eingeschaltet hat (`VirtualizationFirmwareEnabled`) [5] und ob ein Hypervisor läuft (`Win32_ComputerSystem.HypervisorPresent`) [6]. Auf manchen PCs zeigen die CPU-Werte „aus“, obwohl der Windows-Hypervisor läuft. Ein laufender Hypervisor zählt deshalb als „an“.

## So behebst du es
::: include recoveryKey 9 10
1. Starte ins BIOS neu: **Einstellungen > System > Wiederherstellung**, neben **Erweiterter Start** auf **Jetzt neu starten**, dann **Problembehandlung > Erweiterte Optionen > UEFI-Firmwareeinstellungen** (je nach Version „UEFI-Einstellungen“) **> Neu starten** [4].
::: if biosRestart
   **Ins BIOS neu starten** auf der Seite **Problem lösen** in Tunero bringt dich direkt dorthin.
:::
::: if biosKey
   Bei diesem PC kommst du auch hinein, wenn du beim Start **{{biosKey}}** drückst.
:::
::: ifnot biosKey
   Bei vielen PCs kommst du auch hinein, wenn du beim Start **Entf** oder **F2** drückst.
:::
::: if intel
1. Schalte **Intel Virtualization Technology (VT-x)** ein, bei manchen Mainboards **Intel (VMX) Virtualization Technology** genannt, meist auf der CPU- oder Advanced-Seite [4].
::: include menuPath Virtualization
:::
::: ifnot intel
1. Schalte **AMD Virtualization (AMD-V)** ein [4]. Viele Mainboards nennen es **SVM Mode** [7]. Sieht das Menü anders aus, suche nach „SVM“ oder „Virtualization“.
::: include menuPath Virtualization
:::
1. Speichere und beende (meist **F10**).

::: include noStart 11 12

## So prüfst du die Behebung
Starte den Scan erneut. „Virtualisierung (Intel VT-x oder AMD-V) an“ sollte „Ja“ zeigen.

## Quellen
1. https://support.microsoft.com/de-de/windows/security/windows-security/device-security-in-the-windows-security-app
2. https://support.riotgames.com/riot/performance/vanguard-security-requirements
3. https://support.faceit.com/hc/en-us/articles/23117181142556-Windows-Security-Requirements-FAQ
4. https://support.microsoft.com/de-de/windows/experience/enable-virtualization-on-windows
5. https://learn.microsoft.com/de-de/windows/win32/cimwin32prov/win32-processor
6. https://learn.microsoft.com/de-de/windows/win32/cimwin32prov/win32-computersystem
7. https://support.faceit.com/hc/en-us/articles/22851956652956-Known-issues-with-Anti-Cheat-Requirements
8. https://learn.microsoft.com/de-de/windows/security/hardware-security/enable-virtualization-based-protection-of-code-integrity
9. https://learn.microsoft.com/de-de/windows/security/operating-system-security/data-protection/bitlocker/recovery-overview
10. https://support.microsoft.com/de-de/windows/security/encryption/find-your-bitlocker-recovery-key
11. https://www.asus.com/support/faq/1014276/
12. https://www.asus.com/support/faq/1040820/
