# Dunkler Modus für Windows und Apps

## Zusammenfassung
Schaltet Windows und alle Apps, die sich danach richten, in den dunklen Modus, wie Einstellungen > Personalisierung > Farben > Modus auswählen > Dunkel.

## So funktioniert es
Windows kennt einen hellen und einen dunklen Farbmodus, getrennt für Windows selbst und für Apps [1]. Tunero setzt AppsUseLightTheme und SystemUsesLightTheme auf 0 und teilt laufenden Programmen die Änderung mit. Microsoft beschreibt den Schalter [1], dokumentiert den Registry-Wert dahinter aber nicht. Tunero schreibt denselben Wert, den Windows beim Umlegen des Schalters speichert. Wir haben das auf einer echten Windows-11-Installation (26H2) geprüft: Die Änderung wirkt, und Rückgängig machen stellt den alten Zustand wieder her.

## Warum es helfen kann
Schont in dunklen Räumen die Augen und passt zu den dunklen Spiele-Launchern.

## Belege
Reine Geschmackssache, ohne Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
Manche älteren Programme bleiben trotzdem hell.

## Wann du es nicht nutzen solltest
Wenn du den hellen Modus magst.

## Quellen
1. https://support.microsoft.com/en-us/windows/experience/personalization/personalize-your-colors-in-windows
