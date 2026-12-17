# Andocken: keine Vorschläge für die andere Hälfte

## Zusammenfassung
Dockst du ein Fenster an eine Seite an, schlägt Windows keine anderen Fenster mehr für den Rest vor. Das Andocken selbst funktioniert weiter.

## So funktioniert es
Mit „Beim Andocken eines Fensters anzeigen, was daneben angedockt werden kann“ schaltest du die Andockhilfe ein oder aus [1]. Tunero setzt SnapAssist auf 0. Microsoft beschreibt den Schalter [1], dokumentiert den Registry-Wert dahinter aber nicht. Tunero schreibt denselben Wert, den Windows beim Umlegen des Schalters speichert. Wir haben das auf einer echten Windows-11-Installation (26H2) geprüft: Die Änderung wirkt, und Rückgängig machen stellt den alten Zustand wieder her.

## Warum es helfen kann
Du musst nach dem Andocken keine Vorschaubilder mehr wegklicken.

## Belege
Reine Geschmackssache, ohne Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
Das zweite Fenster platzierst du selbst.

## Wann du es nicht nutzen solltest
Wenn du den Bildschirm mit der Andockhilfe aufteilst.

## Quellen
1. https://support.microsoft.com/en-us/windows/experience/snap-your-windows
