# Taskleistenuhr mit Sekunden

## Zusammenfassung
Zeigt die Sekunden in der Uhr der Taskleiste an. Laut Microsoft kostet das mehr Strom.

## So funktioniert es
In den Einstellungen gibt es „Sekunden in der Uhr im Infobereich anzeigen“, mit dem Hinweis, dass das mehr Strom braucht [1]. Tunero setzt ShowSecondsInSystemClock auf 1. Microsoft beschreibt den Schalter [1], dokumentiert den Registry-Wert dahinter aber nicht. Tunero schreibt denselben Wert, den Windows beim Umlegen des Schalters speichert. Wir haben das auf einer echten Windows-11-Installation (26H2) geprüft: Die Änderung wirkt, und Rückgängig machen stellt den alten Zustand wieder her.

## Warum es helfen kann
Praktisch, wenn du etwas auf die Sekunde abpassen willst, etwa den Start eines Matches oder eines Verkaufs.

## Belege
Reine Geschmackssache, ohne Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
Etwas mehr Stromverbrauch, der im Akkubetrieb ins Gewicht fällt [1].

## Wann du es nicht nutzen solltest
Auf einem Notebook, wenn dir die Akkulaufzeit am wichtigsten ist.

## Quellen
1. https://support.microsoft.com/en-us/windows/experience/personalization/customize-the-taskbar-in-windows
