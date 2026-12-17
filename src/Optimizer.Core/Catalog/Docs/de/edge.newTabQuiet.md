# Microsoft Edge: neuer Tab ohne News und Werbung

## Zusammenfassung
Die neue Registerkarte zeigt keinen Microsoft-Feed, keine voreingestellten Top-Websites und keine Bing-Chat-Einstiege. Gilt nicht in Edge-Profilen mit privatem Microsoft-Konto.

## So funktioniert es
NewTabPageContentEnabled = 0 entfernt die Microsoft-Inhalte von der neuen Registerkarte [1]. NewTabPageHideDefaultTopSites blendet die voreingestellten Top-Websites aus [2]. NewTabPageBingChatEnabled = 0 entfernt die drei Bing-Chat-Einstiege im und unter dem Suchfeld [3]. Laut Microsoft ignoriert Edge diese Richtlinien seit Version 116 in Profilen, die mit einem privaten Microsoft-Konto angemeldet sind [4]. Dort gilt weiter deine eigene Einstellung, auch wenn die App die Änderung als erledigt anzeigt.

## Warum es helfen kann
Eine ruhigere neue Registerkarte, die weniger Inhalte von Microsoft-Servern lädt. Die Einstellung betrifft Datenschutz und Bedienung, Framerate und Latenz ändern sich nicht.

## Belege
Es sind Edge-Richtlinien, die Microsoft dokumentiert [1][2][3].

## Nachteile & Risiken
Keine News und kein Wetter mehr auf der neuen Registerkarte. Da es Richtlinien sind, meldet sich Edge im Menü und in den Einstellungen als „von deiner Organisation verwaltet“, und der passende Schalter in den Edge-Einstellungen ist gesperrt. Mit Rückgängig verschwinden die Richtlinien wieder.

## Wann du es nicht nutzen solltest
Wenn du den News-Feed auf der neuen Registerkarte von Edge liest.

## Quellen
1. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies/newtabpagecontentenabled
2. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies/newtabpagehidedefaulttopsites
3. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies/newtabpagebingchatenabled
4. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies
