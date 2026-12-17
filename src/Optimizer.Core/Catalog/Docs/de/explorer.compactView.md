# Datei-Explorer: kompakte Ansicht

## Zusammenfassung
Verkleinert den Abstand zwischen den Dateien im Explorer, genau wie Ansicht > Kompakte Ansicht.

## So funktioniert es
Die kompakte Ansicht verkleinert den Abstand zwischen Dateien [1]. Die App setzt UseCompactMode auf 1. Microsoft beschreibt den Schalter [1], dokumentiert den Registry-Wert dahinter aber nicht. Die App schreibt denselben Wert, den Windows beim Umlegen des Schalters speichert. Auf einer echten Windows-11-Installation (26H2) haben wir geprüft: Die Änderung wirkt, und Rückgängig stellt den alten Zustand wieder her.

## Warum es helfen kann
Mehr Dateien passen auf den Bildschirm, was mit Maus und Tastatur praktisch ist.

## Belege
Reine Geschmackssache, ohne Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
Auf Touchscreens triffst du die kleineren Ziele schlechter.

## Wann du es nicht nutzen solltest
Auf einem Touchscreen.

## Quellen
1. https://support.microsoft.com/en-us/windows/experience/fileexplorer/file-explorer-in-windows
