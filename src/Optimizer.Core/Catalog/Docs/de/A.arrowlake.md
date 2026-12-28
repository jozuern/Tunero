# Intel Core Ultra 200S: BIOS-Update mit Microcode {{min}}
::: status Ok,Unknown,Unsupported
# Intel Core Ultra 200S: Microcode im BIOS
:::

## Zusammenfassung
::: status Problem,Info
::: goal gaming
Dein BIOS lädt einen älteren Microcode als {{min}}. Intels spätere Updates beheben Fehler der Core Ultra 200S, änderten in einem unabhängigen Test in Spielen aber wenig.
:::
::: goal everyday,battery,quiet
Dein BIOS lädt einen älteren Microcode als {{min}}. Intel hat Leistungsprobleme der Core Ultra 200S per BIOS-Update behoben. Beim letzten Update geht es vor allem um Spiele.
:::
:::
::: status Ok
::: goal gaming
Dein BIOS lädt Microcode {{min}} oder neuer und enthält damit Intels Fixes für die Spieleleistung von Core Ultra 200S.
:::
::: goal everyday,battery,quiet
Dein BIOS lädt Microcode {{min}} oder neuer. Intels Korrekturen für das Tempo der Core Ultra 200S sind damit drin.
:::
:::
::: status Unknown,Unsupported
Wir konnten nicht lesen, welchen Microcode dein BIOS lädt. Intel hat Leistungsprobleme der Core Ultra 200S per BIOS-Update behoben. Sieh nach, ob es für dein Mainboard ein neueres gibt.
:::

## Warum das wichtig ist
::: goal gaming
Zum Marktstart blieben Intel-Core-Ultra-200S-Prozessoren (Arrow Lake) in vielen Spielen hinter den Erwartungen zurück. Intel fand fünf Ursachen. Die meisten behebt ein aktuelles BIOS zusammen mit Windows-Updates bis Windows 11 Build 26100.2314 oder neuer. Für die letzte braucht es ein BIOS mit Microcode {{min}} und Intel CSME Firmware Kit 19.0.0.1854v2.2 oder neuer. Intel erwartete dadurch im Schnitt über etwa 35 Spiele eine weitere Verbesserung im einstelligen Prozentbereich [1]. Mainboards mit älterem BIOS fehlen diese Fixes.

Tom's Hardware hat weniger gemessen: Ein Core Ultra 9 285K mit allen Korrekturen war in Spielen auf einem Mainboard etwas langsamer als vorher, um etwa 3 %, und auf einem anderen 3,7 % schneller [7]. Erwarte von dem Update also nicht mehr Tempo in Spielen.
:::
::: goal everyday,battery,quiet
Zum Marktstart waren Intel-Core-Ultra-200S-Prozessoren (Arrow Lake) langsamer als geplant. heise online berichtet von vier Problemen. Am meisten litten Aufgaben, die nur einen Kern nutzen. Aktuelle BIOS-Versionen und Windows-Updates beheben die meisten davon [4]. Für Spiele hat Intel danach noch ein BIOS mit Microcode {{min}} angekündigt, das die Framerate um einen einstelligen Prozentwert erhöhen soll [1][4]. Spielst du nicht, sind die älteren Korrekturen für dich wichtiger als die letzte. Ein aktuelles BIOS enthält sie alle.
:::

## Wie wir es erkennen
Wir lesen das CPU-Modell und die Microcode-Revision aus, die das BIOS lädt. Modellliste und Mindestrevision stehen im Katalog.

## So behebst du es
1. Öffne die Supportseite deines Mainboards ({{board}}).
::: include supportPage
::: include recoveryKey 2 3
::: if min
1. Lade das neueste BIOS herunter, bei dem Microcode {{min}} und CSME-Firmware 19.0.0.1854v2.2 oder neuer angegeben sind [1].
:::
::: ifnot min
1. Lade das neueste BIOS für dein Mainboard herunter [1].
:::
::: include flash
1. Installiere Windows-Updates, bis Windows 11 mindestens Build 26100.2314 anzeigt (Einstellungen > System > Info) [1].

::: include noStart 5 6

## So prüfst du die Behebung
Starte den Scan erneut. Der Microcode aus dem BIOS sollte {{min}} oder neuer sein.

## Quellen
1. https://www.tomshardware.com/pc-components/cpus/intels-arrow-lake-performance-fix-is-now-available-another-update-coming-next-month
2. https://learn.microsoft.com/de-de/windows/security/operating-system-security/data-protection/bitlocker/recovery-overview
3. https://support.microsoft.com/de-de/windows/security/encryption/find-your-bitlocker-recovery-key
4. https://www.heise.de/en/news/Intel-Arrow-Lake-Another-round-of-BIOS-updates-follows-10215012.html
5. https://www.asus.com/support/faq/1014276/
6. https://www.asus.com/support/faq/1040820/
7. https://www.tomshardware.com/pc-components/cpus/intels-arrow-lake-fix-doesnt-fix-overall-gaming-performance-or-correct-the-companys-bad-marketing-claims-core-ultra-200s-still-trails-amd-and-previous-gen-chips
