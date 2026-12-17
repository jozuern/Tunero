# Automatische Wiedergabe auf allen Laufwerken aus

## Zusammenfassung
Eingesteckte USB-Sticks, Discs und Speicherkarten starten keine Programme und öffnen keine Abfrage mehr von selbst.

## So funktioniert es
Sobald ein Medium eingelegt wird, liest die automatische Wiedergabe das Laufwerk, und Setup-Programme oder Musik starten sofort [1]. Die Richtlinie „Automatische Wiedergabe deaktivieren“ für alle Laufwerke (NoDriveTypeAutoRun = 255) schaltet sie überall ab [1].

## Warum es helfen kann
Ein fremder USB-Stick kann beim Einstecken nichts von selbst starten.

## Belege
Microsoft beschreibt die Richtlinie [1]. Sie hat keinen Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
Neue Laufwerke öffnest du selbst im Explorer; die Auswahl für die automatische Wiedergabe in den Einstellungen greift nicht mehr.

## Wann du es nicht nutzen solltest
Wenn du die Abfrage beim Einlegen einer Kamerakarte oder Disc magst.

## Quellen
1. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-autoplay
