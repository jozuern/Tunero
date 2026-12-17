# „Task beenden“ im Taskleistenmenü

## Zusammenfassung
Fügt dem Rechtsklickmenü der Taskleistensymbole „Task beenden“ hinzu. So schließt du ein eingefrorenes Spiel oder Programm ohne Task-Manager.

## So funktioniert es
TaskbarEndTask = 1 schaltet die Option ein, genau wie Einstellungen > System > Erweitert > Task beenden (vor Version 25H2 „Für Entwickler“) [1]. Microsoft beschreibt den Schalter [1], dokumentiert den Registry-Wert dahinter aber nicht. Die App schreibt denselben Wert, den Windows beim Umlegen des Schalters speichert. Auf einer echten Windows-11-Installation (26H2) haben wir geprüft: Die Änderung wirkt, und Rückgängig stellt den alten Zustand wieder her.

## Warum es helfen kann
Ein hängendes Vollbildspiel schließt du schneller.

## Belege
Kein Effekt auf die Leistung.

## Nachteile & Risiken
Beim Beenden gehen ungespeicherte Daten in diesem Programm verloren.

## Wann du es nicht nutzen solltest
Es spricht nichts dagegen.

## Quellen
1. https://learn.microsoft.com/en-us/windows/advanced-settings/
