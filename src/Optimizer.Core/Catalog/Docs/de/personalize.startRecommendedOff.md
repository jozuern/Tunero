# Start ohne Empfohlen

## Zusammenfassung
Entfernt den Bereich Empfohlen (zuletzt geöffnete Dateien, neue Apps, Tipps) aus dem Startmenü. Es zeigt dann nur noch angeheftete Apps und die App-Liste. Dokumentierte Richtlinie ab Pro.

## So funktioniert es
Unter den angehefteten Apps zeigt das Startmenü zuletzt geöffnete Dateien und neu installierte Apps. Die Richtlinie HideRecommendedSection auf 1 entfernt diesen Bereich [1]. Microsoft führt sie für Pro, Enterprise und Education ab Windows 11 22H2 auf [1]. Ein Test in einer virtuellen Maschine mit Windows 11 Pro hat das bestätigt: Mit der Richtlinie fehlte im Startmenü der Bereich Zuletzt verwendet, ohne sie war er wieder da.

## Warum es helfen kann
Das Startmenü ist aufgeräumter, und zuletzt geöffnete Dateien sieht dort nicht mehr jeder, der auf deinen Bildschirm schaut.

## Belege
Die Richtlinie ist dokumentiert [1] und in einer VM unter Windows 11 Pro bestätigt. Sie hat keine Auswirkung auf die Leistung.

## Nachteile & Risiken
Zuletzt geöffnete Dateien und neue Apps erreichst du im Startmenü nicht mehr mit einem Klick. Eventuell zeigt das Startmenü den Hinweis, dass deine Organisation einige Einstellungen verwaltet.

## Wann du es nicht nutzen solltest
Wenn du zuletzt verwendete Dateien über das Startmenü öffnest.

## Quellen
1. https://learn.microsoft.com/de-de/windows/client-management/mdm/policy-csp-start
