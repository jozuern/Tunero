# Start: keine Kategorieansicht

## Zusammenfassung
Das Startmenü zeigt alle Apps als Raster statt nach Kategorien, und Windows sortiert deine Apps nicht mehr im Hintergrund in Kategorien. Pro, Enterprise und Education.

## So funktioniert es
Das neuere Startmenü kann alle Apps nach Kategorien gruppieren, etwa Spiele oder Produktivität, und nutzt diese Ansicht als Standard [2]. Die Richtlinie HideCategoryView = 1 nimmt sie aus der Auswahl, und das Startmenü verwendet standardmäßig das Raster [1]. Außerdem stoppt sie die Hintergrundaufgabe, die deine Apps in Kategorien einsortiert [1]. Microsoft führt die Richtlinie für Pro, Enterprise und Education auf [1]. Bei der Version unterscheiden sich die zwei Seiten: Die Richtlinienliste nennt Windows Insider Preview [1], die Seite zum Startmenü Windows 11 24H2 mit dem Update KB5067036 [2]. Ändert sich Start nicht sofort, melde dich ab und wieder an.

## Warum es helfen kann
Du findest Apps im Raster alphabetisch und nicht in Gruppen, die Windows für dich ausgesucht hat. Nebenbei fällt eine kleine Hintergrundaufgabe weg. Eine Wirkung in Spielen hat niemand gemessen, und wir erwarten auch keine.

## Belege
Microsoft beschreibt die Richtlinie auf zwei Seiten [1][2]. In unserem Test unter Windows 11 Pro 26H2 bot die Auswahl der Ansicht im Startmenü keine Kategorien mehr an, nur noch Raster und Liste. Ein Einfluss auf Framerate oder Latenz ist nicht bekannt.

## Nachteile & Risiken
Die Kategorieansicht kannst du erst wieder wählen, wenn du die Änderung rückgängig machst. Eventuell zeigt das Startmenü den Hinweis, dass deine Organisation einige Einstellungen verwaltet.

## Wann du es nicht nutzen solltest
Wenn du deine Apps gern nach Kategorien sortiert siehst.

## Quellen
1. https://learn.microsoft.com/de-de/windows/client-management/mdm/policy-csp-start
2. https://learn.microsoft.com/en-us/windows/configuration/start/policy-settings
