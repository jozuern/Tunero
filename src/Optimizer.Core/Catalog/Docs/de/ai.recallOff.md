# Recall entfernt

## Zusammenfassung
Macht Recall nicht verfügbar und entfernt seine Komponenten nach einem Neustart. Gespeicherte Momentaufnahmen werden gelöscht, Rückgängig holt sie nicht zurück. Pro, Enterprise und Education.

## So funktioniert es
Mit der Richtlinie AllowRecallEnablement = 0 ist Recall nicht mehr verfügbar: Die Recall-Komponente wird deaktiviert, ihre Dateien verschwinden vom PC, und zuvor gespeicherte Momentaufnahmen werden gelöscht [1]. Für das Entfernen ist ein Neustart nötig [1]. Microsoft nennt die Richtlinie ab Windows 11 24H2 mit dem Update vom April 2025, sie gilt für Pro, Enterprise und Education [1].

## Warum es helfen kann
Recall lässt sich nicht aus Versehen wieder einschalten, und seine Komponenten belegen keinen Platz mehr.

## Belege
Eine von Microsoft beschriebene Windows-Richtlinie [1]. Recall gibt es nur auf Copilot+ PCs, anderswo hat die Richtlinie nichts zu entfernen. Es gibt keine veröffentlichte Messung beim Spielen.

## Nachteile & Risiken
Gespeicherte Recall-Momentaufnahmen werden gelöscht, Rückgängig holt sie nicht zurück [1]. Nach dem Rückgängigmachen kannst du Recall über die Windows-Features wieder hinzufügen. Wenn nur keine neuen Momentaufnahmen entstehen sollen, nutze stattdessen „Recall-Momentaufnahmen aus“.

## Wann du es nicht nutzen solltest
Wenn du Recall nutzt oder später nutzen willst.

## Quellen
1. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-windowsai
