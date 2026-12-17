# Bluescreen zeigt technische Details

## Zusammenfassung
Der Bluescreen zeigt nach einem Absturz auch die Parameter des Stopcodes, das hilft bei der Ursachensuche. Braucht einen Neustart. Wert nicht dokumentiert, getestet.

## So funktioniert es
DisplayParameters = 1 unter SYSTEM\CurrentControlSet\Control\CrashControl lässt den Bluescreen die Parameter des Stopcodes anzeigen [1]. Der Rest des Stopbildschirms bleibt, wie er ist. Microsoft dokumentiert den Wert nicht.

## Warum es helfen kann
Der Stopcode allein verrät oft nicht, welcher Treiber schuld ist. Die Parameter helfen, ihn einzugrenzen, ohne ein Speicherabbild zu öffnen.

## Belege
In einem VM-Test mit Windows 11 Build 26300 löste Hyper-V einen Stoppfehler aus: Mit dem Wert zeigte der Stopbildschirm die vier Parameter klein oben links, nach dem Rückgängigmachen nicht mehr. Framerate und Latenz ändern sich nicht, und Windows schreibt Speicherabbilder wie bisher.

## Nachteile & Risiken
Keine bekannt.

## Wann du es nicht nutzen solltest
Wenn du dir Bluescreens nie ansiehst.

## Quellen
1. https://winaero.com/show-bsod-details-instead-of-the-sad-smiley-in-windows-10/
