# Datei-Explorer: kein Start und kein Katalog (Galerie)

## Zusammenfassung
Entfernt Start und Katalog aus dem Navigationsbereich des Datei-Explorers für dein Konto. Die Werte sind nicht dokumentiert, aber getestet.

## So funktioniert es
Start und Katalog (früher Galerie) sind Shell-Ordner, die im Navigationsbereich angeheftet sind. Eine Kopie ihrer Klassenschlüssel in deinem Konto mit System.IsPinnedToNameSpaceTree = 0 löst dort die Anheftung [1][2]. Microsoft dokumentiert diese Werte nicht.

## Warum es helfen kann
Ein kürzerer Navigationsbereich ohne Einträge, die du nicht brauchst.

## Belege
In einem VM-Test mit Windows 11 Build 26300 zeigte ein neues Explorer-Fenster nach dem Anwenden weder Start noch Katalog, nach Rückgängig wieder beide. Kein Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
Öffnet der Datei-Explorer bei dir mit Start, stell zusätzlich „Explorer öffnet ‚Dieser PC‘“ ein. Zuletzt verwendete Dateien und Fotos bleiben in ihren Ordnern.

## Wann du es nicht nutzen solltest
Wenn du Start oder Katalog nutzt.

## Quellen
1. https://github.com/Raphire/Win11Debloat/blob/master/Regfiles/Hide_Home_from_Explorer.reg
2. https://github.com/Raphire/Win11Debloat/blob/master/Regfiles/Hide_Gallery_from_Explorer.reg
