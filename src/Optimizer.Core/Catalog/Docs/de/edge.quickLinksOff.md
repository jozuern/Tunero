# Microsoft Edge: keine Schnelllinks auf der neuen Registerkarte

## Zusammenfassung
Blendet die Schnelllinks auf der neuen Registerkarte aus und sperrt ihren Schalter. Gilt nicht in Edge-Profilen mit privatem Microsoft-Konto.

## So funktioniert es
Die Richtlinie NewTabPageQuickLinksEnabled = 0 blendet die Schnelllinks auf der neuen Registerkarte aus und sperrt ihren Schalter in den Seiteneinstellungen [1]. Laut Microsoft ignoriert Edge diese Richtlinie seit Version 116 in Profilen, die mit einem privaten Microsoft-Konto angemeldet sind [2]. Dort gilt weiter deine eigene Einstellung, auch wenn die App die Änderung als erledigt anzeigt.

## Warum es helfen kann
Eine aufgeräumte neue Registerkarte, etwa auf einem geteilten PC. Die Einstellung betrifft Datenschutz und Bedienung, Framerate und Latenz ändern sich nicht.

## Belege
Es ist eine Edge-Richtlinie, die Microsoft dokumentiert [1].

## Nachteile & Risiken
Auch deine eigenen Schnelllinks sind ausgeblendet. Da es eine Richtlinie ist, meldet sich Edge im Menü und in den Einstellungen als „von deiner Organisation verwaltet“, und der passende Schalter in den Edge-Einstellungen ist gesperrt. Mit Rückgängig verschwindet die Richtlinie wieder.

## Wann du es nicht nutzen solltest
Wenn du Seiten über die Schnelllinks öffnest.

## Quellen
1. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies/newtabpagequicklinksenabled
2. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies
