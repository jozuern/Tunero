# Microsoft Edge: keine Shopping-Funktionen

## Zusammenfassung
Schaltet Preisvergleich, Gutscheine, Cashback und Express-Checkout auf Shopping-Seiten aus. Gilt nicht in Edge-Profilen mit privatem Microsoft-Konto.

## So funktioniert es
Ist die Richtlinie EdgeShoppingAssistantEnabled an (Standard), nutzt Edge auf Händlerseiten automatisch Shopping-Funktionen und holt Gutscheine und Preise anderer Händler von einem Server [1]. Steht sie auf 0, bietet Edge keine Preisvergleiche, Gutscheine, Cashback-Angebote und keinen Express-Checkout mehr an [1]. Laut Microsoft ignoriert Edge diese Richtlinie seit Version 116 in Profilen, die mit einem privaten Microsoft-Konto angemeldet sind [2]. Dort gilt weiter deine eigene Einstellung, auch wenn die App die Änderung als erledigt anzeigt.

## Warum es helfen kann
Edge schickt die Shops, die du besuchst, nicht mehr an seinen Shopping-Dienst und blendet auf Shopping-Seiten weniger ein. Die Einstellung betrifft Datenschutz und Bedienung, Framerate und Latenz ändern sich nicht.

## Belege
Es ist eine Edge-Richtlinie, die Microsoft dokumentiert [1]. Edge übernimmt sie ohne Neustart [1].

## Nachteile & Risiken
Automatische Gutscheine und Preisvergleiche fallen weg. Da es eine Richtlinie ist, meldet sich Edge im Menü und in den Einstellungen als „von deiner Organisation verwaltet“, und der passende Schalter in den Edge-Einstellungen ist gesperrt. Mit Rückgängig verschwindet die Richtlinie wieder.

## Wann du es nicht nutzen solltest
Wenn du die Gutscheine oder den Preisvergleich in Edge nutzt.

## Quellen
1. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies/edgeshoppingassistantenabled
2. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies
