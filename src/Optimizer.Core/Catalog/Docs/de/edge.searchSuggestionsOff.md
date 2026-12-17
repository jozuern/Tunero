# Microsoft Edge: keine Such- und Seitenvorschläge beim Tippen

## Zusammenfassung
Edge schickt deine Eingaben in der Adressleiste nicht mehr an die Suchmaschine, um Vorschläge zu holen. Gilt nicht in Edge-Profilen mit privatem Microsoft-Konto.

## So funktioniert es
Mit der Richtlinie SearchSuggestEnabled = 0 zeigt Edge beim Tippen in der Adressleiste keine Websuch- und Seitenvorschläge mehr [1]. Laut Microsoft ignoriert Edge diese Richtlinie seit Version 116 in Profilen, die mit einem privaten Microsoft-Konto angemeldet sind [2]. Dort gilt weiter deine eigene Einstellung, auch wenn die App die Änderung als erledigt anzeigt.

## Warum es helfen kann
Was du tippst, bleibt auf dem PC, bis du Enter drückst. Die Einstellung betrifft Datenschutz und Bedienung, Framerate und Latenz ändern sich nicht.

## Belege
Es ist eine Edge-Richtlinie, die Microsoft dokumentiert [1].

## Nachteile & Risiken
Du musst Adressen und Suchbegriffe komplett selbst tippen. Da es eine Richtlinie ist, meldet sich Edge im Menü und in den Einstellungen als „von deiner Organisation verwaltet“, und der passende Schalter in den Edge-Einstellungen ist gesperrt. Mit Rückgängig verschwindet die Richtlinie wieder.

## Wann du es nicht nutzen solltest
Wenn du beim Tippen auf Vorschläge setzt.

## Quellen
1. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies/searchsuggestenabled
2. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies
