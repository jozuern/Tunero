# Microsoft Edge: keine Vorschläge aus Verlauf und Favoriten

## Zusammenfassung
Die Adressleiste schlägt keine Seiten aus deinem Verlauf und deinen Favoriten mehr vor. Gilt nicht in Edge-Profilen mit privatem Microsoft-Konto.

## So funktioniert es
Die Richtlinie LocalProvidersEnabled = 0 schaltet Vorschläge aus lokalen Quellen wie Verlauf und Favoriten in der Adressleiste ab [1]. Edge übernimmt sie nach einem Neustart [1]. Laut Microsoft ignoriert Edge diese Richtlinie seit Version 116 in Profilen, die mit einem privaten Microsoft-Konto angemeldet sind [2]. Dort gilt weiter deine eigene Einstellung, auch wenn die App die Änderung als erledigt anzeigt.

## Warum es helfen kann
Wer deinen PC mitbenutzt, sieht beim Tippen einer Adresse nicht mehr, welche Seiten du besucht hast.

## Belege
Es ist eine Edge-Richtlinie, die Microsoft dokumentiert [1]. Die Vorschläge stammen aus Daten auf diesem PC. Es ändert sich also, was andere am Bildschirm sehen, nicht was den PC verlässt. Die Einstellung betrifft Datenschutz und Bedienung, Framerate und Latenz ändern sich nicht.

## Nachteile & Risiken
Der schnelle Weg zu früher besuchten Seiten fällt weg. Da es eine Richtlinie ist, meldet sich Edge im Menü und in den Einstellungen als „von deiner Organisation verwaltet“, und der passende Schalter in den Edge-Einstellungen ist gesperrt. Mit Rückgängig verschwindet die Richtlinie wieder.

## Wann du es nicht nutzen solltest
Wenn du Seiten öffnest, indem du ein paar Buchstaben ihres Namens tippst.

## Quellen
1. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies/localprovidersenabled
2. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies
