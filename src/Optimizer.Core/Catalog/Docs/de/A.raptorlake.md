# Intel 13./14. Generation: BIOS-Microcode-Update nötig

## Zusammenfassung
::: status Problem
Dein BIOS lädt einen Microcode älter als {{min}}. Intel empfiehlt für Desktop-CPUs der 13./14. Generation {{min}} oder neuer gegen Alterung durch zu hohe Spannung. Aktualisiere das BIOS bald.
:::
::: status Ok
Dein BIOS lädt Microcode {{min}} oder neuer. Er enthält Intels Fixes für die Instabilität der 13./14. Generation.
:::
::: status Unknown,Info,Unsupported
Prüft, ob Intel-Desktop-CPUs der 13./14. Generation einen BIOS-Microcode mit Intels Fix gegen die Instabilität nutzen.
:::

## Warum das wichtig ist
Intel hat festgestellt, dass manche Core-Desktop-Prozessoren der 13. und 14. Generation zu hohe Spannungen anforderten. Dadurch kann eine Taktschaltung in den Kernen altern („Vmin Shift“), und der PC wird instabil [1]. Die Ursache behebt Microcode 0x12B, der per BIOS-Update kommt [1]. Im Mai 2025 folgte 0x12F als Ergänzung für PCs, die tagelang unter leichter Last laufen [2]. Intel empfiehlt das neueste BIOS mit Microcode 0x12F oder neuer, zusammen mit den Intel Default Settings [4]. Die Alterung durch zu hohe Spannung schreitet mit der Zeit fort [1], also spiel das Update lieber früher als später ein. Hier geht es um Stabilität, nicht um einen Leistungs-Tweak. Deshalb ist das Thema als kritisch markiert und bekommt keine Wirkungsbewertung.

## Wie wir es erkennen
Wir lesen das CPU-Modell und die Microcode-Revision aus, die das BIOS geladen hat (`Firmware Record Version` im Registry-Schlüssel des Prozessors, bei älteren Builds `Previous Update Revision`). Windows kann selbst neueren Microcode laden. Hier zählt aber die BIOS-Revision, denn der Fix muss ab dem Einschalten wirken. Modellliste und Mindestrevision stehen im Katalog.

## So behebst du es
1. Notiere dein Mainboard ({{board}}) und öffne die Supportseite des Herstellers.
2. Lade das neueste BIOS, das Intel-Microcode {{min}} oder neuer nennt.
3. **BitLocker:** Ist BitLocker oder die Geräteverschlüsselung aktiv, setze den Schutz vorher aus (Start > **BitLocker verwalten** > **Schutz anhalten**) oder halte den Wiederherstellungsschlüssel bereit. Oft liegt er in deinem Microsoft-Konto. Nach einem BIOS-Update oder einer Änderung am TPM oder an der Startkonfiguration kann Windows beim nächsten Start danach fragen [5][6].
4. Aktualisiere das BIOS nach der Anleitung des Herstellers (ASUS EZ Flash, MSI M-Flash, Gigabyte Q-Flash, ASRock Instant Flash). Schalte den PC während des Updates nicht aus.
5. Wähle nach dem Update im BIOS das Energieprofil **Intel Default Settings**, falls es angeboten wird [4].
6. Stürzt der PC mit dem neuen BIOS und den Intel Default Settings weiter ab, wende dich an den PC-Hersteller oder den Intel-Support. Intel tauscht betroffene Prozessoren aus und hat die Garantie dafür auf bis zu fünf Jahre ab Kauf verlängert [3][4].

## So prüfst du die Behebung
Starte den Scan erneut. Der Microcode aus dem BIOS sollte {{min}} oder neuer sein.

## Quellen
1. https://community.intel.com/t5/Processors/Intel-Core-13th-and-14th-Gen-Desktop-Instability-Root-Cause/m-p/1633442
2. https://community.intel.com/t5/Processors/Intel-Core-13th-and-14th-Gen-Vmin-Shift-Instabilty-Update-New/m-p/1686948
3. https://community.intel.com/t5/Processors/July-2024-Update-on-Instability-Reports-on-Intel-Core-13th-and/m-p/1617113
4. https://www.intel.com/content/www/us/en/support/articles/000102331/processors.html
5. https://learn.microsoft.com/de-de/windows/security/operating-system-security/data-protection/bitlocker/recovery-overview
6. https://learn.microsoft.com/de-de/windows/security/operating-system-security/data-protection/bitlocker/operations-guide
