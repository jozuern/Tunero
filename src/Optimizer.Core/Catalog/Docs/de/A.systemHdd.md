# Windows ist auf einer Festplatte installiert
::: status Ok,Unknown,Unsupported
# Laufwerk mit Windows
:::

## Zusammenfassung
::: status Problem
::: goal gaming
Windows läuft von der Festplatte {{disk}}. Der Start, Updates und das Laden von Spielen dauern viel länger als mit einer SSD.
:::
::: goal everyday,battery,quiet
Windows läuft von der Festplatte {{disk}}. Der Start, Updates und das Öffnen von Programmen dauern viel länger als mit einer SSD.
:::
:::
::: status Ok
Windows läuft von einer SSD ({{disk}}).
:::
::: status Unknown,Info,Unsupported
::: if disk
Windows sagt nicht, ob {{disk}} eine SSD oder eine Festplatte ist. Such im Internet nach dem Modellnamen, dann weißt du es.
:::
::: ifnot disk
Wir konnten nicht lesen, von welcher Art Laufwerk Windows läuft.
:::
:::

## Warum das wichtig ist
::: goal gaming
Windows liest ständig viele kleine Dateien: beim Start, für Updates, für die Auslagerungsdatei, für Shader-Caches und wenn Spiele laden. Bei jedem zufälligen Zugriff muss eine Festplatte warten, bis sich die Scheibe weitergedreht hat. Bei 7200 U/min dauert eine Umdrehung 8,3 ms, die Wartezeit liegt also im Mittel bei etwa 4,2 ms, noch bevor sich der Kopf überhaupt bewegt [1]. Eine SSD hat keine beweglichen Teile und braucht nur einen Bruchteil davon. Liegt Windows auf einer Festplatte, können Spiele ruckeln, sobald das System im Hintergrund auf die Platte zugreift.
:::
::: goal everyday,battery,quiet
Windows liest ständig viele kleine Dateien: beim Start, für Updates, für die Auslagerungsdatei und wenn ein Programm aufgeht. Bei jedem zufälligen Zugriff muss eine Festplatte warten, bis sich die Scheibe weitergedreht hat. Bei 7200 U/min dauert eine Umdrehung 8,3 ms, die Wartezeit liegt also im Mittel bei etwa 4,2 ms, noch bevor sich der Kopf überhaupt bewegt [1]. Eine SSD hat keine beweglichen Teile und braucht nur einen Bruchteil davon. Arbeitet Windows im Hintergrund auf einer Festplatte, müssen andere Programme womöglich mitwarten.
:::

## Wie wir es erkennen
Wir suchen den Datenträger, auf dem das Windows-Volume liegt, und lesen seinen Medientyp über die Windows-Speicherverwaltung aus.

## So behebst du es
1. Baue eine SSD ein (NVMe, wenn das Mainboard einen M.2-Steckplatz hat, sonst SATA).
1. Zieh Windows um: Entweder installierst du es neu auf der SSD (am saubersten) oder du klonst das System mit dem Migrationstool des SSD-Herstellers.
::: include recoveryKey 2 3
1. Stelle danach im BIOS die SSD als erstes Startlaufwerk ein. Behalte die Festplatte für Dateien und Medien.

## So prüfst du die Behebung
Starte den Scan erneut. Der Windows-Datenträger sollte den Medientyp „SSD“ zeigen.

## Quellen
1. https://www.seagate.com/files/www-content/product-content/barracuda-fam/barracuda-new/en-us/docs/100817550m.pdf
2. https://learn.microsoft.com/de-de/windows/security/operating-system-security/data-protection/bitlocker/recovery-overview
3. https://support.microsoft.com/de-de/windows/security/encryption/find-your-bitlocker-recovery-key
