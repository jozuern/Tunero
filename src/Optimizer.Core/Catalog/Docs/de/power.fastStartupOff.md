# Schnellstart aus

## Zusammenfassung
Macht aus „Herunterfahren“ wieder ein echtes Herunterfahren. Treiber starten beim nächsten Einschalten frisch, statt aus einer Ruhezustandsdatei geladen zu werden.

## So funktioniert es
Mit Schnellstart schließt Windows beim Herunterfahren alle Apps und meldet alle Benutzer ab. Dann speichert es Kernel und geladene Treiber in der Ruhezustandsdatei und stellt sie beim nächsten Start wieder her [1]. Tunero setzt HiberbootEnabled auf 0, den dokumentierten Wert zum Abschalten des Schnellstarts [2]. Ohne Schnellstart initialisiert Windows bei jedem Start alle Treiber neu. Erzwingt deine Organisation den Schnellstart per Richtlinie, hat die Richtlinie Vorrang [3].

## Warum es helfen kann
Probleme, die sich in einem Treiber aufbauen (etwa nach einem GPU-Treiberupdate), verschwinden dann auch beim normalen Herunterfahren und nicht nur beim Neustart. Auch Dual Boot und BIOS-Änderungen laufen berechenbarer.

## Belege
Kein Effekt auf die FPS. Ein Kaltstart dauert länger als ein Schnellstart [1], wie viel länger, hängt vom PC ab.

## Nachteile & Risiken
Langsamerer Kaltstart.

## Wann du es nicht nutzen solltest
Nicht nötig, wenn du selten herunterfährst oder dir die Startzeit wichtiger ist als ein frischer Treiberzustand.

## Quellen
1. https://learn.microsoft.com/en-us/windows-hardware/drivers/kernel/distinguishing-fast-startup-from-wake-from-hibernation
2. https://learn.microsoft.com/en-us/windows/configuration/unified-write-filter/hibernate-once-resume-many-horm
3. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-admx-wininit
