# Nutzbarer RAM

## Zusammenfassung
::: status Problem
{{installed}} RAM sind eingebaut, Windows kann aber nur {{usable}} nutzen. Vielleicht wird ein Modul nicht erkannt, oder in Windows ist ein Speicherlimit gesetzt.
:::
::: status Info
::: variant graphics
{{installed}} RAM sind eingebaut, {{usable}} davon kann Windows nutzen. Den Rest reserviert sehr wahrscheinlich die integrierte Grafik.
:::
::: variant unclear
{{installed}} RAM sind eingebaut, {{usable}} davon kann Windows nutzen. Vielleicht reserviert eine integrierte Grafik den Rest. Wie viel sie nimmt, konnten wir nicht lesen.
:::
::: variant edition
{{installed}} RAM sind eingebaut, {{usable}} davon kann Windows nutzen. Windows Home nutzt höchstens {{homeLimit}}, das ist also zu erwarten.
:::
:::
::: status Ok
Windows kann {{usable}} von {{installed}} eingebautem RAM nutzen. Das ist normal, ein kleiner Teil ist immer reserviert.
:::
::: status Unknown,Unsupported
Wir konnten nicht lesen, wie viel RAM Windows nutzen kann. Es steht unter Einstellungen > System > Info.
:::

## Warum das wichtig ist
RAM, den Windows nicht nutzen kann, ist bezahlt und tut nichts. Brauchen Spiele, Browser und Windows mehr, als übrig ist, lagert Windows Daten auf das Laufwerk aus, und das zeigt sich als Ruckeln. Ein kleiner Unterschied ist normal, denn BIOS und Treiber reservieren Adressraum für Geräte [1].
::: variant graphics,unclear
Eine integrierte Grafik nutzt einen Teil des RAM als Grafikspeicher. In vielen BIOS-Versionen kannst du einstellen, wie viel. Ein großer Anteil kann richtig sein, zum Beispiel bei einem Handheld für Spiele.
:::
::: variant edition
Microsoft begrenzt Windows 11 Home und Windows 10 Home auf {{homeLimit}} RAM. Windows Pro nutzt bis zu 2 TB [5]. Defekt ist nichts, der Rest bleibt nur ungenutzt.
:::

## Wie wir es erkennen
Wir vergleichen den eingebauten RAM (die Module und die Angabe in den Tabellen der Firmware [1]) mit der Menge, die Windows als nutzbar meldet. Ein Ergebnis gibt es nur, wenn mehr als ein Viertel und mehr als 2 GB fehlen. Beide Grenzen haben wir selbst gewählt. Bei Windows Home zählen wir nur den RAM, den diese Edition nutzen kann [5]. Den fehlenden Teil vergleichen wir mit dem Grafikspeicher, den Windows für eine integrierte Grafik nennt: Ist er deutlich größer, erklärt sie ihn nicht. Welche der Ursachen unten zutrifft, kann die Prüfung nicht erkennen.

## So behebst du es
::: status Problem
1. Prüfe, ob in Windows ein Limit gesetzt ist, manche Tweak-Anleitungen tun das: Drücke **Windows+R**, gib `msconfig` ein und öffne **Start > Erweiterte Optionen**. **Maximaler Speicher** muss aus sein. Dasselbe Limit kann als `truncatememory` oder `removememory` in den Starteinstellungen stehen [2]. Starte nach einer Änderung neu.
2. Fahre den PC herunter, zieh den Netzstecker und setze jedes Speichermodul neu ein, bis die Riegel einrasten.
::: ifnot laptop
3. Starte mit nur einem Modul, in dem Steckplatz, den das Handbuch für ein einzelnes Modul nennt, und probiere so alle durch. Fehlt ein Modul auch allein im BIOS, ist es defekt. Läuft jedes Modul allein, liegt es eher am Steckplatz.
4. Nach einem neuen CPU-Kühler: Zu viel Druck auf einer Seite kann einen Speicherkanal kosten. Löse den Kühler und zieh ihn gleichmäßig an.
:::
::: if laptop
3. Fehlt der RAM auch im BIOS, lass den Speicher vom Hersteller oder in einer Werkstatt testen.
:::
:::
::: variant unclear
1. Prüfe, ob in Windows ein Limit gesetzt ist, manche Tweak-Anleitungen tun das: Drücke **Windows+R**, gib `msconfig` ein und öffne **Start > Erweiterte Optionen**. **Maximaler Speicher** muss aus sein. Dasselbe Limit kann als `truncatememory` oder `removememory` in den Starteinstellungen stehen [2]. Starte nach einer Änderung neu.
1. Suche im BIOS nach der Größe des Grafikspeichers (**UMA Frame Buffer Size**, **iGPU Memory** oder **DVMT**). Ist er etwa so groß wie der fehlende Teil, ist das der Grund.
1. Passt beides nicht, fahre den PC herunter, zieh den Netzstecker und setze jedes Speichermodul neu ein, bis die Riegel einrasten.
:::
::: variant edition
Nichts zu tun. Nur eine andere Edition wie Windows Pro nutzt den Rest.
:::
::: variant graphics
::: goal gaming
Spielst du mit der integrierten Grafik, musst du nichts tun. Wenn nicht:
:::
::: goal everyday,battery,quiet
Fordern deine Programme die integrierte Grafik stark, etwa beim Videoschnitt, musst du nichts tun. Wenn nicht:
:::
::: include recoveryKey 3 4
::: include openBios
1. Suche im BIOS nach der Größe des Grafikspeichers (**UMA Frame Buffer Size**, **iGPU Memory** oder **DVMT**) und stelle sie auf **Auto** oder einen kleineren Wert.
1. Fehlt der RAM danach immer noch, suche nach einem Limit in Windows: Drücke **Windows+R**, gib `msconfig` ein und öffne **Start > Erweiterte Optionen**. **Maximaler Speicher** muss aus sein: Mit so einer Startoption nutzt Windows nicht den ganzen Speicher [2]. Ist er aus, wird vielleicht ein Modul nicht erkannt: Fahre den PC herunter, zieh den Netzstecker und setze jedes Modul neu ein.

::: include noStart 6 7
:::
::: status Ok,Unknown,Unsupported
Nichts zu tun.
:::

## So prüfst du die Behebung
Starte den Scan erneut. Der Task-Manager zeigt den fehlenden Teil unter Leistung > Arbeitsspeicher als **Für Hardware reserviert**.

## Quellen
1. https://learn.microsoft.com/en-us/windows/win32/api/sysinfoapi/nf-sysinfoapi-getphysicallyinstalledsystemmemory
2. https://learn.microsoft.com/en-us/windows-hardware/drivers/devtest/boot-parameters-to-manipulate-memory
3. https://learn.microsoft.com/de-de/windows/security/operating-system-security/data-protection/bitlocker/recovery-overview
4. https://support.microsoft.com/de-de/windows/security/encryption/find-your-bitlocker-recovery-key
5. https://learn.microsoft.com/en-us/windows/win32/memory/memory-limits-for-windows-releases
6. https://www.asus.com/support/faq/1014276/
7. https://www.asus.com/support/faq/1040820/
