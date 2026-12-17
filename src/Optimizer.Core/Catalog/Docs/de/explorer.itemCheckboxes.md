# Datei-Explorer: Kontrollkästchen für Elemente

## Zusammenfassung
Zeigt neben Dateien und Ordnern ein Kontrollkästchen, mit dem du mehrere auswählen kannst, genau wie Ansicht > Anzeigen > Elementkontrollkästchen.

## So funktioniert es
Die Elementkontrollkästchen zeigen neben Dateien und Ordnern ein Kästchen [1]. Die App setzt AutoCheckSelect auf 1. Microsoft beschreibt den Schalter [1], dokumentiert den Registry-Wert dahinter aber nicht. Die App schreibt denselben Wert, den Windows beim Umlegen des Schalters speichert. Auf einer echten Windows-11-Installation (26H2) haben wir geprüft: Die Änderung wirkt, und Rückgängig stellt den alten Zustand wieder her.

## Warum es helfen kann
Du wählst mehrere Dateien aus, ohne Strg gedrückt zu halten.

## Belege
Reine Geschmackssache, ohne Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
Neben den Dateinamen wird es etwas unruhiger.

## Wann du es nicht nutzen solltest
Wenn du Dateien lieber mit Strg und Umschalt auswählst.

## Quellen
1. https://support.microsoft.com/en-us/windows/experience/fileexplorer/file-explorer-in-windows
