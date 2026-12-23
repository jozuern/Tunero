# Bildschirm auf höchste Refresh-Rate stellen

## Zusammenfassung
Stellt den Monitor auf die höchste Refresh-Rate, die Windows bei der aktuellen Auflösung anbietet, genau wie die Auswahl unter Einstellungen > System > Bildschirm.

## So funktioniert es
Die App ändert den Anzeigemodus über die Windows-Anzeige-API: gleiche Auflösung, höchste angebotene Refresh-Rate [1]. Der neue Modus gilt sofort und wird in deinem Benutzerprofil gespeichert [1]. Rückgängig stellt die vorherige Rate wieder ein.

## Warum es helfen kann
Mit 144 Hz statt 60 Hz zeigt der Bildschirm alle 6,9 ms statt alle 16,7 ms ein neues Bild. Das bedeutet flüssigere Bewegung und weniger Verzögerung.

## Belege
Die Refresh-Rate begrenzt direkt, wie viele Bilder du siehst. Je größer der Abstand zum Maximum war, desto größer der Gewinn: groß von 60 auf 144 Hz (16,7 auf 6,9 ms pro Bild), klein von 144 auf 165 Hz (6,9 auf 6,1 ms).

## Nachteile & Risiken
Bleibt der Bildschirm schwarz oder flackert er, schaffen Kabel oder Anschluss diese Rate nicht. Windows fragt nicht nach einer Bestätigung und setzt nach einer Änderung durch eine App nicht von selbst zurück. Nutze Rückgängig auf der Seite **Änderungen** von einem anderen Bildschirm aus, oder stelle unter Einstellungen > System > Bildschirm > Erweiterte Anzeige eine niedrigere Rate ein.

## Wann du es nicht nutzen solltest
Nicht nötig, wenn der Bildschirm schon mit seinem Maximum läuft.

## Quellen
1. https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-changedisplaysettingsexw
