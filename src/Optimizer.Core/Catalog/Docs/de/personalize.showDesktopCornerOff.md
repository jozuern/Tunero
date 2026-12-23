# Taskleiste: keine Desktop-Ecke

## Zusammenfassung
Ein Klick in die rechte Ecke der Taskleiste minimiert nicht mehr alle Fenster.

## So funktioniert es
Unter „Verhalten der Taskleiste“ gibt es „Wählen Sie die äußerste Ecke der Taskleiste aus, um den Desktop anzuzeigen“ [1]. Tunero setzt TaskbarSd auf 0. Microsoft beschreibt den Schalter [1], dokumentiert den Registry-Wert dahinter aber nicht. Tunero schreibt denselben Wert, den Windows beim Umlegen des Schalters speichert. Wir haben das auf einer echten Windows-11-Installation (26H2) geprüft: Die Änderung wirkt, und Rückgängig machen stellt den alten Zustand wieder her.

## Warum es helfen kann
Ein Fehlklick in die Ecke minimiert nicht mehr dein Spiel oder deine Arbeit.

## Belege
Reine Geschmackssache, ohne Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
Den Desktop zeigst du stattdessen mit Windows + D.

## Wann du es nicht nutzen solltest
Wenn du über die Ecke zum Desktop wechselst.

## Quellen
1. https://support.microsoft.com/en-us/windows/experience/personalization/customize-the-taskbar-in-windows
