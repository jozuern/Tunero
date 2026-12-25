# Datei-Explorer: nicht im Hintergrund vorladen

## Zusammenfassung
Windows hält kein verstecktes Explorer-Fenster mehr im Hintergrund bereit. Das spart etwas RAM, dafür öffnet sich der Datei-Explorer etwas langsamer. Pro, Enterprise und Education.

## So funktioniert es
Damit der Datei-Explorer schneller aufgeht, kann Windows im Hintergrund schon ein Fenster anlegen, bevor du es brauchst. Die Richtlinie DisableFileExplorerPrelaunch = 1 verhindert das [1]. Microsoft führt sie für Pro, Enterprise und Education ab Windows 11 24H2 Build 26100.8099 auf [1]. Melde dich ab und wieder an, damit kein vorher angelegtes Fenster offen bleibt. Dieselbe Wahl gibt es auch in den Ordneroptionen des Datei-Explorers auf der Registerkarte **Ansicht**: die Option zum Vorladen von Fenstern [3].

## Warum es helfen kann
Es wird etwas Arbeitsspeicher frei. Windows Latest hat in einer virtuellen Maschine mit 4 GB RAM rund 35 MB gemessen: 32,4 MB ohne und 67,4 MB mit Vorladen [2]. Das kann höchstens auf einem PC mit sehr wenig RAM eine Rolle spielen.

## Belege
Microsoft beschreibt die Richtlinie [1], ihr Registry-Wert steht in der Gruppenrichtlinienvorlage von Windows 11 (Explorer.admx). Dazu kommt eine Messung des Speicherbedarfs in einer Vorabversion von Windows vom November 2025 [2]. Keine Messung zeigt eine Wirkung in Spielen.

## Nachteile & Risiken
Der Datei-Explorer öffnet sich langsamer. Im selben Test ging er mit Vorladen schneller auf, auch unter Volllast, und dem Autor war das die 35 MB wert [2].

## Wann du es nicht nutzen solltest
Auf den meisten PCs: Ab 8 GB RAM merkst du von 35 MB nichts, und der schnellere Start bringt mehr.

## Quellen
1. https://learn.microsoft.com/de-de/windows/client-management/mdm/policy-csp-fileexplorer
2. https://www.windowslatest.com/2025/11/28/tested-windows-11s-faster-file-explorer-preloaded-is-still-slower-than-windows-10-and-uses-additional-ram/
3. https://www.elevenforum.com/t/enable-or-disable-preloading-file-explorer-in-windows-11.42282/
