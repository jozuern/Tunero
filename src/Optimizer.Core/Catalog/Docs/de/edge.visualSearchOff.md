# Microsoft Edge: keine visuelle Suche auf Bildern

## Zusammenfassung
Entfernt die visuelle Suche beim Zeigen auf Bilder, aus dem Kontextmenü und aus der Seitenleiste. Gilt nicht in Edge-Profilen mit privatem Microsoft-Konto.

## So funktioniert es
Mit der visuellen Suche findest du Inhalte zu Dingen auf einem Bild [1]. Mit der Richtlinie VisualSearchEnabled = 0 bietet Edge sie nicht mehr an, weder beim Zeigen auf Bilder noch im Kontextmenü oder in der Suche der Seitenleiste [1]. Die visuelle Suche in der Webaufnahme hat eine eigene Richtlinie [1]. Laut Microsoft ignoriert Edge diese Richtlinie seit Version 116 in Profilen, die mit einem privaten Microsoft-Konto angemeldet sind [2]. Dort gilt weiter deine eigene Einstellung, auch wenn die App die Änderung als erledigt anzeigt.

## Warum es helfen kann
Keine Suchschaltfläche mehr über Bildern, und durch einen Fehlklick landen Bilder nicht in der visuellen Suche. Die Einstellung betrifft Datenschutz und Komfort, Framerate und Latenz ändern sich nicht.

## Belege
Es ist eine Edge-Richtlinie, die Microsoft dokumentiert [1].

## Nachteile & Risiken
Du kannst ein Bild nicht mehr direkt aus Edge im Web suchen. Da es eine Richtlinie ist, meldet sich Edge im Menü und in den Einstellungen als „von deiner Organisation verwaltet“, und der passende Schalter in den Edge-Einstellungen ist gesperrt. Mit Rückgängig verschwindet die Richtlinie wieder.

## Wann du es nicht nutzen solltest
Wenn du die visuelle Suche auf Bildern nutzt.

## Quellen
1. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies/visualsearchenabled
2. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies
