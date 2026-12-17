# Klassisches F8-Startmenü

## Zusammenfassung
Bringt das Menü Erweiterte Optionen zurück, das sich beim Start mit F8 öffnet. Damit kommst du in den abgesicherten Modus, ohne dass Windows erst startet. Ändert die Startkonfiguration.

## So funktioniert es
Die Startkonfiguration bootmenupolicy legt fest, welches Startmenü Windows nutzt. Ab Windows 10 ist Standard voreingestellt, mit Legacy steht das Menü Erweiterte Optionen (F8) zur Verfügung [1]. Mit Standard erscheint das Menü nur in bestimmten Fällen, etwa nach einem Startfehler [1]. Die App setzt Legacy. Das Menü ändert sich beim nächsten Neustart.

## Warum es helfen kann
Wenn Windows nicht mehr richtig startet, kommst du mit F8 in den abgesicherten Modus, statt auf die automatische Reparatur zu warten.

## Belege
Microsoft dokumentiert die Einstellung [1]. Sie ändert nur das Startmenü und hat keinen Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
Bei PCs, die sehr schnell starten, bleibt wenig Zeit für F8. Änderungen an der Startkonfiguration sind Expertenänderungen: Die App sichert vorher die Startkonfigurationsdaten (BCD), und Rückgängig stellt das Menü wieder auf Standard.

## Wann du es nicht nutzen solltest
Wenn du den abgesicherten Modus nicht brauchst oder dein PC so schnell startet, dass du F8 nicht rechtzeitig erwischst.

## Quellen
1. https://learn.microsoft.com/en-us/windows-hardware/drivers/devtest/bcdedit--set
