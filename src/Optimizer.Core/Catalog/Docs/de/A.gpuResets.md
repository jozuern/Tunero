# Grafikkarte antwortete nicht
::: status Ok,Unknown,Unsupported
# Neustarts des Grafiktreibers
:::

## Zusammenfassung
::: variant resets
::: status Problem,Info
::: if one
Die Grafikkarte oder ihr Treiber ist in den letzten 30 Tagen einmal ausgefallen. Typisch ist ein Bild, das kurz einfriert oder schwarz wird.
:::
::: ifnot one
Aussetzer der Grafikkarte oder ihres Treibers in den letzten 30 Tagen: {{count}}. Typisch ist ein Bild, das kurz einfriert oder schwarz wird.
:::
:::
:::
::: variant driverErrors
Der NVIDIA-Treiber hat in den letzten 30 Tagen Fehler notiert ({{count}}). Was sie bedeuten, sagt NVIDIA nicht. Ohne schwarzes Bild oder Abstürze musst du nichts tun.
:::
::: variant default
::: status Ok
Windows musste die Grafikkarte in den letzten 30 Tagen nicht zurücksetzen.
:::
::: status Unknown,Info,Unsupported,Problem
Wir konnten die Ereignisprotokolle nicht lesen und wissen deshalb nicht, ob die Grafikkarte ausgesetzt hat. Scanne noch einmal.
:::
:::

## Warum das wichtig ist
Wird die Grafikkarte mit einer Aufgabe nicht innerhalb von zwei Sekunden fertig, hält Windows sie für eingefroren und setzt sie zurück. Du siehst ein Flackern oder ein schwarzes Bild, und manche Programme zeigen danach nichts mehr oder schließen sich. Passiert das mehr als fünfmal in einer Minute, hält Windows mit einem Bluescreen an [1]. Als Ursachen nennt Microsoft einen veralteten Treiber, Übertaktung, Speichereinstellungen, zu wenig Kühlung oder Strom und defekte Teile [2].

## Wie wir es erkennen
Wir lesen die Einträge der letzten 30 Tage: die Meldung von Windows, dass der Anzeigetreiber zurückgesetzt wurde (Display 4101), seine Berichte über eine Grafikkarte, die nicht antwortete (Live-Dumps 117 und 141 [2][5]), oder über einen schwarzen Bildschirm (1A8 und 1B8 [6][7]) und die eigenen Fehler des NVIDIA-Treibers (nvlddmkm 13, 14 und 153). Ein Bericht über einen schwarzen Bildschirm, den jemand selbst ausgelöst hat (Tastenkombination, Lautstärketasten oder langes Drücken des Netzschalters), zählt nicht als Aussetzer. Einträge innerhalb von zwei Minuten zählen als ein Aussetzer. Die eigenen Fehler des Treibers zählen nur dann als Aussetzer, wenn in dem Moment ein Programm abstürzte oder der PC ausging. Die beim Herunterfahren und bei einer Treiberinstallation lassen wir weg. Ein Problem sind drei Aussetzer, zwei an einem Tag oder einer direkt vor einer unerwarteten Abschaltung. Diese Zahlen sind unsere Einschätzung.

## So behebst du es
::: variant resets
::: if sinceDriver
1. Es begann, nachdem der Grafiktreiber vom {{sinceDriver}} installiert wurde. Das ist ein Hinweis, kein Beweis. Kehre zur Version davor zurück.
::: if nvidia
   Entferne den NVIDIA-Grafiktreiber unter **Einstellungen > Apps > Installierte Apps** und installiere die ältere Version von {{driverUrl}}. Von **Vorheriger Treiber** im Geräte-Manager rät NVIDIA ab, weil dabei nicht zuverlässig alle Dateien zurückkommen [8].
:::
::: ifnot nvidia
   Geräte-Manager > **Grafikkarten** > deine Karte > **Eigenschaften** > **Treiber** > **Vorheriger Treiber**.
:::
:::
1. Schalte Übertaktung und Undervolting der Grafikkarte ab, auch in Tools wie MSI Afterburner [2].
::: if driverUrl
1. Installiere den neuesten Grafiktreiber von {{driverUrl}} [2].
:::
::: ifnot driverUrl
1. Installiere den neuesten Grafiktreiber vom Hersteller der Karte oder des PCs [2].
:::
::: if laptop
1. Microsoft nennt zu wenig Kühlung als Ursache [2]: Halte die Lüftungsschlitze frei (nicht auf weichen Unterlagen) und prüfe, ob die Lüfter laufen.
1. Hört es nicht auf, lass den Laptop vom Hersteller oder in einer Werkstatt prüfen.
:::
::: ifnot laptop
1. Prüfe, ob die Stromkabel der Karte fest stecken, ob das Netzteil genug Leistung hat und ob alle Lüfter laufen [2].
::: include recoveryKey 3 4
1. Schalte das Speicherprofil (XMP oder EXPO) im BIOS testweise ab: Auch Speichereinstellungen nennt Microsoft als Ursache [2].
1. Hört es nicht auf, teste die Karte in einem anderen PC. Fällt sie dort auch aus, ist sie wahrscheinlich defekt.
:::
:::
::: variant driverErrors
1. Nur wenn du auch ein schwarzes Bild oder Abstürze siehst: Schalte die Übertaktung der Grafikkarte ab und installiere den neuesten Treiber.
:::
::: variant default
Nichts zu tun.
:::

## So prüfst du die Behebung
Nutze den PC ein paar Tage wie gewohnt und starte den Scan dann erneut. Alte Aussetzer bleiben 30 Tage aufgelistet: Vergleiche das Datum des letzten.

## Quellen
1. https://learn.microsoft.com/en-us/windows-hardware/drivers/display/timeout-detection-and-recovery
2. https://learn.microsoft.com/en-us/windows-hardware/drivers/debugger/bug-check-0x117---video-tdr-timeout-detected
3. https://learn.microsoft.com/de-de/windows/security/operating-system-security/data-protection/bitlocker/recovery-overview
4. https://support.microsoft.com/de-de/windows/security/encryption/find-your-bitlocker-recovery-key
5. https://learn.microsoft.com/en-us/windows-hardware/drivers/debugger/bug-check-0x141---video-engine-timeout-detected
6. https://learn.microsoft.com/en-us/windows-hardware/drivers/debugger/bug-check-0x1a8--video-dxgkrnl-black-screen-livedump
7. https://learn.microsoft.com/en-us/windows-hardware/drivers/debugger/bug-check-0x1b8--video-miniport-black-screen-livedump
8. https://us.download.nvidia.com/Windows/621.40/621.40-geforce-win11-x64-release-notes.pdf
