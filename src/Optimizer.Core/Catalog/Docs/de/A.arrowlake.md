# Intel Core Ultra 200S: BIOS-Update mit Microcode {{min}}

## Zusammenfassung
::: status Problem
Dein BIOS lädt einen Microcode älter als {{min}}. Intels spätere Updates für Core Ultra 200S beheben Leistungsprobleme in Spielen.
:::
::: status Ok
Dein BIOS lädt Microcode {{min}} oder neuer und enthält damit Intels Fixes für die Spieleleistung von Core Ultra 200S.
:::
::: status Unknown,Info,Unsupported
Prüft, ob Core-Ultra-200S-Desktop-CPUs einen BIOS-Microcode mit Intels Fixes für die Spieleleistung nutzen.
:::

## Warum das wichtig ist
Zum Marktstart blieben Intel-Core-Ultra-200S-Prozessoren (Arrow Lake) in vielen Spielen hinter den Erwartungen zurück. Intel fand fünf Ursachen. Die meisten behebt ein aktuelles BIOS zusammen mit Windows-Updates bis Windows 11 Build 26100.2314 oder neuer. Für die letzte braucht es ein BIOS mit Microcode {{min}} und Intel CSME Firmware Kit 19.0.0.1854v2.2 oder neuer. Intel erwartete dadurch im Schnitt über etwa 35 Spiele eine weitere Verbesserung im einstelligen Prozentbereich [1]. Mainboards mit älterem BIOS fehlen diese Fixes.

## Wie wir es erkennen
Wir lesen das CPU-Modell und die Microcode-Revision aus, die das BIOS lädt. Modellliste und Mindestrevision stehen im Katalog.

## So behebst du es
1. Öffne die Supportseite deines Mainboards ({{board}}).
2. **BitLocker:** Ist BitLocker oder die Geräteverschlüsselung aktiv, setze den Schutz vorher aus (Start > **BitLocker verwalten** > **Schutz anhalten**) oder halte den Wiederherstellungsschlüssel bereit. Oft liegt er in deinem Microsoft-Konto. Nach einem BIOS-Update oder einer Änderung am TPM oder an der Startkonfiguration kann Windows beim nächsten Start danach fragen [2][3].
3. Installiere das neueste BIOS, das Microcode {{min}} und CSME-Firmware 19.0.0.1854v2.2 oder neuer nennt, und folge dabei der Anleitung des Herstellers [1].
4. Installiere Windows-Updates, bis Windows 11 mindestens Build 26100.2314 anzeigt (Einstellungen > System > Info) [1].

## So prüfst du die Behebung
Starte den Scan erneut. Der Microcode aus dem BIOS sollte {{min}} oder neuer sein.

## Quellen
1. https://community.intel.com/t5/Blogs/Tech-Innovation/Client/Field-Update-1-of-2-Intel-Core-Ultra-200S-Series-Performance/post/1650490
2. https://learn.microsoft.com/de-de/windows/security/operating-system-security/data-protection/bitlocker/recovery-overview
3. https://learn.microsoft.com/de-de/windows/security/operating-system-security/data-protection/bitlocker/operations-guide
