# Datei-Explorer: versteckte Dateien anzeigen

## Zusammenfassung
Zeigt versteckte Dateien und Ordner wie AppData an, genau wie Ansicht > Anzeigen > Ausgeblendete Elemente im Explorer. Geschützte Systemdateien bleiben verborgen.

## So funktioniert es
Der Explorer zeigt ausgeblendete Elemente, wenn du Ansicht > Anzeigen > Ausgeblendete Elemente wählst [1]. Die App setzt Hidden auf 1. Microsoft beschreibt den Schalter [1], dokumentiert den Registry-Wert dahinter aber nicht. Die App schreibt denselben Wert, den Windows beim Umlegen des Schalters speichert. Auf einer echten Windows-11-Installation (26H2) haben wir geprüft: Die Änderung wirkt, und Rückgängig stellt den alten Zustand wieder her.

## Warum es helfen kann
Spielstände, Mods und Konfigurationsdateien liegen oft in versteckten Ordnern wie AppData.

## Belege
Reine Geschmackssache, ohne Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
Ordner und Desktop zeigen mehr Einträge, die du versehentlich löschen kannst.

## Wann du es nicht nutzen solltest
Wenn andere diesen PC nutzen und versteckte Ordner nicht sehen sollen.

## Quellen
1. https://support.microsoft.com/en-us/windows/experience/fileexplorer/file-explorer-in-windows
