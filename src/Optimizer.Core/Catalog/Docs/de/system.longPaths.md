# Lange Dateipfade

## Zusammenfassung
Erlaubt Apps, die es unterstützen, Dateipfade mit mehr als 260 Zeichen. Hilft bei tief verschachtelten Projektordnern, etwa in Entwickler-Tools und Mod-Managern.

## So funktioniert es
Windows begrenzt Pfade auf 260 Zeichen. Das ändert sich nur, wenn LongPathsEnabled = 1 gesetzt ist und die App in ihrem Manifest angibt, dass sie lange Pfade unterstützt [1][2]. Jeder Prozess liest den Wert nur einmal, nach einem Neustart sehen ihn alle Apps [1].

## Warum es helfen kann
In Apps mit Unterstützung scheitert das Kopieren oder Entpacken tief verschachtelter Ordner nicht mehr an zu langen Pfaden.

## Belege
Microsoft beschreibt die Einstellung [1][2]. Sie hat keinen Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
Apps ohne Unterstützung für lange Pfade können solche Pfade weiter nicht nutzen [1].

## Wann du es nicht nutzen solltest
Wenn du nie mit tief verschachtelten Ordnern arbeitest.

## Quellen
1. https://learn.microsoft.com/en-us/windows/win32/fileio/maximum-file-path-limitation
2. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-admx-filesys
