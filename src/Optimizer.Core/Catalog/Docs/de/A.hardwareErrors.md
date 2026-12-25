# Hardwarefehler

## Zusammenfassung
::: status Problem
::: if fatal
Die Hardware hat in den letzten 30 Tagen einen schweren Fehler gemeldet. Typische Ursachen sind Hitze, Übertaktung und defekte Teile.
:::
::: ifnot fatal
Die Hardware hat in den letzten 30 Tagen Fehler gemeldet ({{count}}) und selbst korrigiert. Dahinter kann eine instabile Einstellung oder ein defektes Teil stecken.
:::
:::
::: status Info
::: if one
Die Hardware hat in den letzten 30 Tagen einen Fehler gemeldet und selbst korrigiert. Verloren ging nichts. Behalte im Blick, ob weitere folgen.
:::
::: ifnot one
Die Hardware hat in den letzten 30 Tagen Fehler gemeldet ({{count}}) und selbst korrigiert. Verloren ging nichts. Behalte im Blick, ob weitere folgen.
:::
:::
::: status Ok
::: if few
Die Hardware hat in den letzten 30 Tagen nur einzelne Fehler auf einer PCI-Express-Verbindung korrigiert. Du musst nichts tun.
:::
::: ifnot few
Die Hardware hat Windows in den letzten 30 Tagen keine Fehler gemeldet.
:::
:::
::: status Unknown,Unsupported
Wir konnten das System-Ereignisprotokoll nicht lesen und wissen deshalb nicht, ob die Hardware Fehler gemeldet hat. Scanne noch einmal.
:::

## Warum das wichtig ist
Prozessor, RAM und PCI-Express-Geräte prüfen ihre eigene Arbeit. Einen korrigierten Fehler haben Hardware oder Firmware schon behoben, wenn Windows davon erfährt. Nach einem schweren hält Windows mit einem Bluescreen an, damit der Fehler nicht noch mehr anrichtet [1]. Als Ursachen schwerer Fehler nennt Microsoft Hitze, defekte Hardware, RAM, einen Prozessor kurz vor dem Ausfall und Übertaktung [2].
::: variant pcie
Ein PCI-Express-Fehler nennt das Gerät oder den Anschluss, der ihn bemerkt hat. Hinter einem Anschluss können die Karte, ihr Steckplatz oder ein Riser-Kabel stecken: Der Eintrag sagt nicht, woran es liegt.
:::

## Wie wir es erkennen
Wir lesen die Einträge des Hardwarefehler-Protokolls von Windows (WHEA-Logger) der letzten 30 Tage aus dem System-Protokoll: 18 bis 21, 28 und 29 für den Prozessor, 22, 23 und 46 bis 49 für den RAM, 16, 17, 40 und 41 für PCI Express sowie 1, 2, 24 bis 27 und 42 bis 45 für andere oder nicht genannte Teile. Ein schwerer Fehler ist ein Problem. Korrigierte Fehler von Prozessor oder RAM sind es ab drei, oder wenn sich der PC am selben Tag auch unerwartet abgeschaltet hat. Korrigierte PCI-Express-Fehler zählen ab zehn am Tag und sind nur dann ein Problem, wenn auch die Grafikkarte oder das Laufwerk dahinter Fehler hat. Korrigierte Fehler anderer Teile sind ein Hinweis. Diese Zahlen sind unsere Einschätzung, Microsoft nennt keine.

## So behebst du es
::: status Problem,Info
::: variant processor,memory,other
::: include recoveryKey 4 5
1. Schalte jede Übertaktung und jedes Undervolting testweise ab, im BIOS auch das Speicherprofil (XMP oder EXPO). Kommen keine neuen Fehler, schalte die Einstellungen einzeln wieder ein.
1. Prüfe, ob alle Lüfter laufen und wie heiß der Prozessor unter Last wird (Throttling-Test auf der Seite Leistung in Tunero) [2].
1. Prüfe den RAM mit der Windows-Speicherdiagnose: Drücke Windows+R, gib `mdsched.exe` ein und lass den PC neu starten. Mit F1 während des Tests kommst du zum erweiterten Test [3]. Findet der Test nichts, beweist das nicht, dass der RAM in Ordnung ist.
1. Installiere das neueste BIOS vom Hersteller des Mainboards oder PCs.
1. Kommen auch mit den Standardwerten weiter Fehler, lass Prozessor und RAM beim Händler oder Hersteller prüfen.
:::
::: variant pcie
1. Schalte den PC aus, zieh den Netzstecker und steck diese Karte oder dieses Laufwerk noch einmal fest ein: **{{device}}**. Hängt sie an einem Riser-Kabel, teste sie ohne das Kabel.
1. Installiere den neuesten Treiber dafür.
::: include recoveryKey 4 5
1. Installiere das neueste BIOS vom Hersteller des Mainboards oder PCs. Bleiben die Fehler, stell den Steckplatz dort testweise eine PCI-Express-Generation niedriger ein.
:::
:::
::: status Ok,Unknown,Unsupported
Nichts zu tun.
:::

## So prüfst du die Behebung
Nutze den PC ein paar Tage normal und starte den Scan dann erneut. Alte Fehler bleiben 30 Tage aufgelistet: Vergleiche das Datum des letzten.

## Quellen
1. https://learn.microsoft.com/en-us/windows-hardware/drivers/whea/hardware-errors-and-error-sources
2. https://learn.microsoft.com/en-us/windows-hardware/drivers/debugger/bug-check-0x124---whea-uncorrectable-error
3. https://learn.microsoft.com/en-us/windows-hardware/drivers/debugger/bug-check-0x154--unexpected-store-exception
4. https://learn.microsoft.com/de-de/windows/security/operating-system-security/data-protection/bitlocker/recovery-overview
5. https://support.microsoft.com/de-de/windows/security/encryption/find-your-bitlocker-recovery-key
