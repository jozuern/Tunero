# Dynamische Beleuchtung aus

## Zusammenfassung
Schaltet die dynamische Beleuchtung von Windows aus, damit nur noch die RGB-Software von Tastatur, Maus oder PC-Hersteller die Beleuchtung steuert.

## So funktioniert es
Mit „Dynamische Beleuchtung auf meinen Geräten verwenden“ schaltest du die Funktion ein oder aus. Ist sie aus, verhalten sich die Geräte wie ohne dynamische Beleuchtung [1]. Tunero setzt AmbientLightingEnabled auf 0. Microsoft beschreibt den Schalter [1], dokumentiert den Registry-Wert dahinter aber nicht. Tunero schreibt denselben Wert, den Windows beim Umlegen des Schalters speichert. Wir haben das auf einer echten Windows-11-Installation (26H2) geprüft: Die Änderung wirkt, und Rückgängig machen stellt den alten Zustand wieder her.

## Warum es helfen kann
Windows und die RGB-Software des Herstellers kommen sich bei der Beleuchtung nicht mehr in die Quere.

## Belege
Reine Geschmackssache, ohne Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
Effekte, die du unter Einstellungen > Personalisierung > Dynamische Beleuchtung eingerichtet hast, laufen nicht mehr.

## Wann du es nicht nutzen solltest
Wenn du die Beleuchtung über Windows steuerst.

## Quellen
1. https://support.microsoft.com/en-us/windows/hardware/input-devices/control-dynamic-lighting-devices-in-windows
