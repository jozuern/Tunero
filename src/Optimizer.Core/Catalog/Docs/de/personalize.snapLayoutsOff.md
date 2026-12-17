# Andocken: keine Layouts an der Maximieren-Schaltfläche und am oberen Rand

## Zusammenfassung
Beim Zeigen auf die Maximieren-Schaltfläche oder beim Ziehen eines Fensters an den oberen Rand erscheinen keine Andocklayouts mehr.

## So funktioniert es
In den Einstellungen gibt es getrennte Schalter für Andocklayouts an der Maximieren-Schaltfläche (Snap-Flyout) und am oberen Bildschirmrand (Snap-Leiste) [1]. Tunero setzt EnableSnapAssistFlyout und EnableSnapBar auf 0. Microsoft beschreibt den Schalter [1], dokumentiert die Registry-Werte dahinter aber nicht. Tunero schreibt dieselben Werte, die Windows beim Umlegen des Schalters speichert. Wir haben das auf einer echten Windows-11-Installation (26H2) geprüft: Die Änderung wirkt, und Rückgängig machen stellt den alten Zustand wieder her.

## Warum es helfen kann
Beim Verschieben oder Maximieren von Fenstern erscheint kein Layoutfeld mehr.

## Belege
Reine Geschmackssache, ohne Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
Layouts bleiben mit Windows + Z erreichbar.

## Wann du es nicht nutzen solltest
Wenn du deine Fenster mit den Layouts anordnest.

## Quellen
1. https://support.microsoft.com/en-us/windows/experience/snap-your-windows
