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

Ist es dein einziger Bildschirm, probiere zuerst ein anderes Kabel oder einen Fernseher. Hilft das nicht, starte Windows mit niedriger Auflösung: Dann nutzt es eine niedrige Refresh-Rate, und du kannst eine andere wählen [2]. So kommst du ohne Bild dorthin: Schalte den PC ein und halte, sobald das Logo erscheint, den Ein-/Ausschalter gedrückt, bis der PC ausgeht. Mach das zweimal hintereinander. Beim dritten Start öffnet Windows die Wiederherstellung [3]. Wähle dort **Problembehandlung > Erweiterte Optionen > Starteinstellungen > Neu starten** und dann die Option **3** [2]. Ist das Laufwerk verschlüsselt, fragt Windows nach dem Wiederherstellungsschlüssel [2].

## Wann du es nicht nutzen solltest
Nicht nötig, wenn der Bildschirm schon mit seinem Maximum läuft.

## Quellen
1. https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-changedisplaysettingsexw
2. https://support.microsoft.com/en-us/windows/windows-startup-settings-1af6ec8c-4d4a-4b23-adb7-e76eef0b847f
3. https://support.microsoft.com/en-us/windows/windows-recovery-environment-0eb14733-6301-41cb-8d26-06a12b42770b
