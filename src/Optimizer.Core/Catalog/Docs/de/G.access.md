# Anforderungen der Anti-Cheats

## Zusammenfassung
::: status Problem
Ein installierter Anti-Cheat ({{antiCheats}}) braucht etwas, das auf diesem PC aus ist oder fehlt: {{missing}}. Solange das so ist, starten seine Spiele nicht.
:::
::: status Info
::: variant sometimes
Alles, was deine Spiele immer brauchen, ist an. Je nach Spiel, Modus oder Konto kann mit {{antiCheats}} auch das nötig sein: {{optional}}.
:::
::: variant pawnIo
FACEIT ist installiert und dazu eine alte Version des Sensortreibers PawnIO ({{pawnIo}}), die FACEIT blockiert hat. Aktualisiere oder entferne den Treiber vor dem nächsten Match.
:::
::: variant boardFirmware
Alles ist an, aber das BIOS deines {{board}} ist von vor Dezember 2025. Riot Vanguard sperrt manche Mainboards, bis ihr BIOS aktualisiert ist.
:::
::: variant baseline
Auf diesem PC aus oder nicht vorhanden: {{missing}}. Spiele mit strengen Anti-Cheats (Valorant, FACEIT, Battlefield 6) starten nicht, Call of Duty sperrt Online-Modi.
:::
:::
::: status Ok
::: variant none
Kein Kernel-Anti-Cheat gefunden. UEFI-Start, Secure Boot und TPM 2.0 sind an. Das ist das Minimum, das Spiele mit strengen Anti-Cheats verlangen.
:::
::: variant default
Was die installierten Anti-Cheats ({{antiCheats}}) verlangen, ist an. Die Details zeigen alle Anti-Cheats, die wir kennen, auch die von Valorant und FACEIT.
:::
:::
::: status Unknown,Unsupported
Wir konnten nicht jede Sicherheitsfunktion lesen, die Anti-Cheats vor dem Spielstart prüfen. In den Details siehst du, welche unbekannt ist.
:::

## Warum das wichtig ist
Mehrere aktuelle Anti-Cheats erlauben das Spielen nur auf PCs mit einer geprüften Startkette. Fehlt eine geforderte Funktion, zeigt das Spiel einen Fehler und startet nicht. Deshalb empfiehlt Tunero nie, diese Funktionen für mehr Leistung abzuschalten. Solange ein strenger Anti-Cheat installiert ist, fragt Tunero außerdem vor jeder Änderung nach, die eine davon abschalten würde. Auch Call of Duty verlangt TPM 2.0 und Secure Boot mit UEFI-Start [11]: Ohne sie sperren Warzone und Modern Warfare 4 jeden Online-Modus. Black Ops 7 sperrt einzelne Modi, etwa Ranglistenspiele, und kann dich getrennt zuordnen.

Die Liste in Tunero hat eine Zeile für jeden Anti-Cheat, den wir kennen, die installierten zuerst. „Bereit“ heißt: Was er immer verlangt, ist an, soweit Windows es meldet. Die Hersteller können ihre Anforderungen jederzeit ändern.

**Riot Vanguard** (Riot-Spiele) verlangt TPM 2.0 und Secure Boot [2][3]. Je nach PC kann es vor dem Spielstart zusätzlich Speicherintegrität (HVCI) und IOMMU verlangen [1]. Meldet Vanguard VAN: RESTRICTION, braucht es das Firmware-TPM (Intel PTT oder AMD fTPM). Ein separates TPM-Modul reicht dann nicht [3]. Von manchen Spielern verlangt es auch ein neueres Windows, bis zu Build 26100 (24H2) [24].
::: if boardFirmware
Im Dezember 2025 hat Riot einen Fehler in der Firmware mancher Mainboards von ASUS, Gigabyte, MSI und ASRock beschrieben: Sie meldeten den DMA-Schutz als aktiv, obwohl die IOMMU nicht richtig gestartet war. Windows zeigt dann alles als an, und Vanguard sperrt das Spiel trotzdem, bis das BIOS aktualisiert ist [18]. Dein BIOS ist vom {{biosDate}}, also älter als die Korrekturen der Hersteller. Ob dein Modell betroffen ist, steht in der Liste des Herstellers. Deshalb ist das nur ein Hinweis.
:::

**FACEIT** verlangt seit dem 25. November 2025 von allen Spielern UEFI-Start, TPM 2.0 und Secure Boot [4]. IOMMU zusammen mit virtualisierungsbasierter Sicherheit (VBS) wird in Wellen eingeführt, schon für viele Spieler und für alle über 3.000 Elo [4][5]. Manche Spieler sollen außerdem die Speicherintegrität einschalten [6].

**EA Javelin** kann in einigen EA-Spielen Secure Boot verlangen. EA hat einstellbare Secure-Boot-Anforderungen mit Battlefield 2042 eingeführt, und Battlefield 6 verlangt Secure Boot und TPM 2.0 [7][8]. Die Hilfeseite von EA nennt EA SPORTS FC und Spiele mit Javelin als Spiele, die unter Windows 11 Secure Boot verlangen [25].
::: if unverified_javelin
Den Dienstnamen, an dem wir Javelin erkennen, haben wir noch nicht bestätigt. Deshalb ist dieser Eintrag als nicht geprüft markiert.
:::

**Easy Anti-Cheat** hat keine festen Anforderungen. Der Entwickler jedes Spiels kann Secure Boot, TPM, IOMMU oder Speicherintegrität für einzelne Modi, einzelne Konten oder alle Spieler verlangen [9][10]. Unter Windows-Insider- und Beta-Builds verlangen Spiele, die es über Epic Online Services nutzen, Secure Boot, TPM und Speicherintegrität [10].

**BattlEye** verlangt keine dieser Funktionen, aber eine kann es aufhalten: Ist der **Hardware-erzwungene Stapelschutz im Kernelmodus** an, lädt Windows 11 den Treiber von BattlEye nicht, und das Spiel meldet „Driver Load Error (1275)“. Der Hersteller von BattlEye rät, diese eine Funktion in der Windows-Sicherheit unter **Kernisolierung** auszuschalten und neu zu starten [23]. Sie schützt Windows vor einer Art von Angriffen auf Treiber. Schalte sie deshalb nur aus, wenn du ein Spiel mit BattlEye spielst.
::: if pawnIo
**PawnIO** ist ein Treiber, den Programme wie Fan Control und die Sensoren von Tunero nutzen. FACEIT lief nicht, wenn er geladen war. Laut Entwickler sollte das seit Version 2.1.0 behoben sein, im Februar 2026 hat er die Meldung als gelöst geschlossen [17]. FACEIT kann das mit jedem Update ändern.
:::

## Wie wir es erkennen
Wir lesen den Firmware-Typ (UEFI oder Legacy), den Secure-Boot-Status, die TPM-Version, den Status der virtualisierungsbasierten Sicherheit und der Speicherintegrität (`Win32_DeviceGuard`) [14], die IOMMU (den DMA-Schutz, den Windows für die virtualisierungsbasierte Sicherheit meldet [14], und die Tabelle, in der die Firmware ihre IOMMUs aufführt [19]) und den Partitionsstil des Systemdatenträgers aus. Installierte Anti-Cheats erkennen wir an ihrer Dienst- und Treiberregistrierung, deshalb finden wir Vanguard auch im Modus „bei Bedarf“. Ohne DMA-Schutz und ohne diese Tabelle hat Windows keine IOMMU, die es nutzen könnte: Bei einem Prozessor, der eine hat, ist sie dann im BIOS aus, oder das Mainboard bietet sie nicht an. In einer virtuellen Maschine und bei anderen Prozessoren bleibt sie „Unbekannt“, das ist kein Problem. Kann Windows den Status der virtualisierungsbasierten Sicherheit nicht melden, gilt die Speicherintegrität als unbekannt und nicht als aus. Dasselbe gilt für die Anti-Cheats, wenn sich die installierte Software nicht auslesen ließ.

## So behebst du es
::: if boardFirmware
**BIOS des Mainboards:** nur wenn Vanguard eine Einschränkung meldet oder du auf Nummer sicher gehen willst: Installiere das neueste BIOS von der Supportseite deines {{board}}. Prüfe danach, ob IOMMU, Secure Boot und TPM noch an sind, wie Riot es für IOMMU rät [20].
::: if supportUrl

Supportseite: {{supportUrl}}
:::
:::
::: if pawnIo
1. **PawnIO:** Aktualisiere es auf der Seite **Updates und neue Apps** auf 2.1.0 oder neuer oder entferne es unter Einstellungen > Apps > Installierte Apps und starte neu. Starte den Anti-Cheat von FACEIT vor einem Match einmal, dann siehst du, ob er den Treiber annimmt [17]. Die Schritte darunter gelten nur für fehlende Sicherheitsfunktionen.
:::
::: status Ok
Nichts zu tun.
:::
::: variant sometimes
Alles, was deine Spiele immer brauchen, ist an. Schalte das nur ein, wenn ein Spiel danach fragt: **{{optional}}**.
:::
::: if missing
::: if missingOne
Auf diesem PC fehlt nur eins: **{{missing}}**. Lass alles andere, wie es ist.
:::
::: ifnot missingOne
Auf diesem PC fehlt: **{{missing}}**. Lass alles andere, wie es ist.
:::
::: if optional
Manche Spiele, Modi oder Konten verlangen außerdem: {{optional}}. Schalte das nur ein, wenn ein Spiel danach fragt.
:::
:::
::: if unread
Dazu hat Windows uns nichts gesagt: **{{unread}}**. Sieh erst nach, bevor du etwas änderst.
:::
::: status Unknown
::: ifnot missing
::: ifnot unread
UEFI-Start, Secure Boot und TPM 2.0 sind an. Welche Anti-Cheats installiert sind, konnten wir nicht lesen. Wir wissen deshalb nicht, ob einer mehr verlangt.
:::
:::
:::
::: if biosStep
::: include recoveryKey 15 16
::: if missing_uefi
::: if mbr
1. **UEFI und GPT:** Sichere jetzt deine Dateien: Der nächste Befehl ändert die Aufteilung des Systemlaufwerks. Prüfe es in einer Eingabeaufforderung, die du als Administrator öffnest, mit `mbr2gpt /validate /allowFullOS` und wandle es danach mit `mbr2gpt /convert /allowFullOS` um. Ist das Laufwerk verschlüsselt, muss der Schutz dafür angehalten sein. Danach startet Windows nur noch, wenn CSM aus ist [12]: Das ist einer der nächsten Schritte.
:::
:::
::: include openBios
:::
::: if missing_uefi
1. **UEFI:** Schalte im BIOS **CSM** (Legacy-Start) ab, damit der PC im reinen UEFI-Modus startet.
::: include menuPath Csm
:::
::: if unread_uefi
1. **UEFI (nicht lesbar):** Drücke Win+R und starte `msinfo32`. Bei „BIOS-Modus“ sollte „UEFI“ stehen.
:::
::: if missing_secureBoot
1. **Secure Boot:** Stelle im BIOS auf der Seite für Start oder Sicherheit Secure Boot auf **Enabled** (bei ASUS-Mainboards: OS Type **Windows UEFI mode**). Manche Mainboards brauchen vorher „Install default Secure Boot keys“.
::: include menuPath SecureBoot
:::
::: if unread_secureBoot
1. **Secure Boot (nicht lesbar):** Drücke Win+R und starte `msinfo32`. Bei „Sicherer Startzustand“ sollte „Ein“ stehen. Ist er aus, schalte Secure Boot im BIOS auf der Seite für Start oder Sicherheit ein.
::: include menuPath SecureBoot
:::
::: if missing_tpm2
1. **TPM 2.0:** Schalte im BIOS **Intel PTT** oder **AMD fTPM** ein, oft unter „Security“ oder „Trusted Computing“ [5].
::: include menuPath Tpm
:::
::: if unread_tpm2
1. **TPM 2.0 (nicht lesbar):** Drücke Win+R und starte `tpm.msc`. Dort sollte stehen, dass das TPM einsatzbereit ist, und als Spezifikationsversion 2.0. Wenn nicht, schalte im BIOS **Intel PTT** oder **AMD fTPM** ein [5].
::: include menuPath Tpm
:::
::: if virtualizationStep
1. **Virtualisierung:** Schalte im BIOS **Intel Virtualization Technology (VT-x)** oder **SVM Mode** (AMD) ein. Speicherintegrität und VBS brauchen sie [6][13].
::: include menuPath Virtualization
:::
::: if missing_iommu
1. **IOMMU:** Schalte im BIOS **VT-d** (Intel), **IOMMU** oder **AMD-Vi** (AMD) ein [5].
::: include menuPath Iommu
:::
::: if missing_hvci
1. **Speicherintegrität und VBS:** Windows-Sicherheit > Gerätesicherheit > **Details zur Kernisolierung** > **Speicherintegrität**, danach neu starten [13][14]. Die Speicherintegrität ist eine Funktion von VBS, damit schaltest du also auch VBS ein [14]. Manche Treiber vertragen sich nicht mit der Speicherintegrität und können Fehler oder selten einen Bluescreen verursachen [14].
:::
::: if unread_hvci
Fragt ein Spiel nach der **Speicherintegrität**: Ob sie an ist, hat Windows uns nicht gesagt. Du siehst es unter Windows-Sicherheit > Gerätesicherheit > **Details zur Kernisolierung** [13].
:::
::: if unread_iommu
Fragt ein Spiel nach **IOMMU**: Ob sie an ist, sagt Windows nicht sicher. Im BIOS heißt sie **VT-d** (Intel), **IOMMU** oder **AMD-Vi** (AMD) und muss eingeschaltet sein [5].
::: if menuIommu

Auf deinem {{board}}: **{{menuIommu}}**.
:::
:::
::: if biosStep

::: include noStart 21 22
:::

## So prüfst du die Behebung
Starte den Scan erneut. Jede geforderte Funktion sollte „Ja“ oder „Aktiv“ zeigen, beim TPM sollte 2.0 stehen und bei IOMMU „Verfügbar“ („Unbekannt“ ist dort kein Problem). Die Fehlercode-Seite des Anti-Cheats nennt die genaue Anforderung, die er prüft.

## Quellen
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
12. https://learn.microsoft.com/de-de/windows/deployment/mbr-to-gpt
13. https://support.microsoft.com/de-de/windows/security/windows-security/device-security-in-the-windows-security-app
14. https://learn.microsoft.com/de-de/windows/security/hardware-security/enable-virtualization-based-protection-of-code-integrity
15. https://learn.microsoft.com/de-de/windows/security/operating-system-security/data-protection/bitlocker/recovery-overview
16. https://support.microsoft.com/de-de/windows/security/encryption/find-your-bitlocker-recovery-key
17. https://github.com/namazso/PawnIO.Setup/issues/1
18. https://www.riotgames.com/en/news/vanguard-security-update-motherboard
19. https://docs.kernel.org/arch/x86/iommu.html
20. https://support.riotgames.com/en-us/riot/support-tools/enabling-iommu
21. https://www.asus.com/support/faq/1014276/
22. https://www.asus.com/support/faq/1040820/
23. https://www.battleye.com/support/faq/
24. https://support.riotgames.com/en-us/riot/penalties/error-van-restriction
25. https://help.ea.com/en/articles/technical-issues/secure-boot/
