# Taskleiste: keine Badges auf Apps

## Zusammenfassung
Blendet die kleinen Zähler und Status-Badges auf Taskleistensymbolen aus, wie der Schalter „Badges auf Taskleisten-Apps anzeigen“.

## So funktioniert es
Die Taskleiste kann auf ihren Symbolen Badges anzeigen [1]. Die App setzt TaskbarBadges auf 0. Microsoft beschreibt den Schalter [1], dokumentiert den Registry-Wert dahinter aber nicht. Die App schreibt denselben Wert, den Windows beim Umlegen des Schalters speichert. Auf einer echten Windows-11-Installation (26H2) haben wir geprüft: Die Änderung wirkt, und Rückgängig stellt den alten Zustand wieder her.

## Warum es helfen kann
Weniger Ablenkung durch Zähler für Ungelesenes.

## Belege
Reine Geschmackssache, ohne Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
Ungelesenes siehst du nicht mehr auf einen Blick.

## Wann du es nicht nutzen solltest
Wenn du über die Zähler Nachrichten im Blick behältst.

## Quellen
1. https://support.microsoft.com/en-us/windows/experience/personalization/customize-the-taskbar-in-windows
