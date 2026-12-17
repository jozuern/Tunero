# Defekte Verknüpfungen: keine Laufwerkssuche

## Zusammenfassung
Fehlt das Ziel einer Verknüpfung, meldet Windows das sofort, statt die Laufwerke nach der Datei abzusuchen.

## So funktioniert es
Ohne diese Richtlinien sucht Windows nach dem fehlenden Ziel einer Verknüpfung: Es durchsucht alle zugehörigen Pfade und nutzt die NTFS-Dateiverfolgung [1]. NoResolveSearch = 1 überspringt die gründliche Laufwerkssuche, NoResolveTrack = 1 die Verfolgung über die Datei-ID [1]. Windows meldet dann nur, dass die Datei nicht gefunden wurde [1].

## Warum es helfen kann
Wenn du eine alte Verknüpfung anklickst, musst du nicht warten, und auf langsamen oder Netzlaufwerken gibt es keine Datenträgeraktivität.

## Belege
Es sind Windows-Richtlinien, die Microsoft dokumentiert [1]. Kein Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
Eine Verknüpfung zu einer verschobenen Datei repariert Windows nicht mehr automatisch, du legst eine neue an.

## Wann du es nicht nutzen solltest
Wenn du oft Dateien verschiebst und darauf setzt, dass Verknüpfungen sie finden.

## Quellen
1. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-admx-startmenu
