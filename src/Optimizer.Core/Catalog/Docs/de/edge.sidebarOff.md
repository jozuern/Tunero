# Microsoft Edge: keine Seitenleiste

## Zusammenfassung
Blendet die Seitenleiste, die Startleiste am rechten Rand von Edge, dauerhaft aus. Gilt nicht in Edge-Profilen mit privatem Microsoft-Konto.

## So funktioniert es
Mit der Richtlinie HubsSidebarEnabled = 0 erscheint die Seitenleiste nie [1]. Seit Edge 141 hat die Copilot-Schaltfläche in der Symbolleiste eine eigene Richtlinie für Arbeitskonten, diese Richtlinie hier steuert sie also nicht [1]. Laut Microsoft ignoriert Edge die Richtlinie seit Version 116 in Profilen, die mit einem privaten Microsoft-Konto angemeldet sind [2]. Dort gilt weiter deine eigene Einstellung, auch wenn die App die Änderung als erledigt anzeigt.

## Warum es helfen kann
Mehr Platz für Webseiten und ein Bereich weniger, der im Hintergrund Webinhalte lädt. Die Einstellung betrifft Datenschutz und Komfort, Framerate und Latenz ändern sich nicht.

## Belege
Es ist eine Edge-Richtlinie, die Microsoft dokumentiert [1]. Edge übernimmt sie ohne Neustart [1].

## Nachteile & Risiken
Apps und Tools, die du an die Seitenleiste angeheftet hast, erreichst du dort nicht mehr. Da es eine Richtlinie ist, meldet sich Edge im Menü und in den Einstellungen als „von deiner Organisation verwaltet“, und der passende Schalter in den Edge-Einstellungen ist gesperrt. Mit Rückgängig verschwindet die Richtlinie wieder.

## Wann du es nicht nutzen solltest
Wenn du Apps oder Tools in der Edge-Seitenleiste nutzt.

## Quellen
1. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies/hubssidebarenabled
2. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies
