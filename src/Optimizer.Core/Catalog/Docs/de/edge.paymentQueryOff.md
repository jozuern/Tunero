# Microsoft Edge: Seiten dürfen nicht nach gespeicherten Zahlungsmethoden fragen

## Zusammenfassung
Websites können Edge nicht mehr fragen, ob du Zahlungsmethoden gespeichert hast. Gilt nicht in Edge-Profilen mit privatem Microsoft-Konto.

## So funktioniert es
Mit der Richtlinie PaymentMethodQueryEnabled = 0 erfahren Seiten, die PaymentRequest.canMakePayment oder hasEnrolledInstrument aufrufen, dass keine Zahlungsmethoden verfügbar sind [1]. Laut Microsoft ignoriert Edge diese Richtlinie seit Version 116 in Profilen, die mit einem privaten Microsoft-Konto angemeldet sind [2]. Dort gilt weiter deine eigene Einstellung, auch wenn die App die Änderung als erledigt anzeigt.

## Warum es helfen kann
Ein Detail weniger, das Seiten über dich erfahren. Die Einstellung betrifft Datenschutz und Bedienung, Framerate und Latenz ändern sich nicht.

## Belege
Es ist eine Edge-Richtlinie, die Microsoft dokumentiert [1].

## Nachteile & Risiken
Manche Shops bieten die schnelle Zahlung mit einer gespeicherten Karte nicht mehr an. Da es eine Richtlinie ist, meldet sich Edge im Menü und in den Einstellungen als „von deiner Organisation verwaltet“, und der passende Schalter in den Edge-Einstellungen ist gesperrt. Mit Rückgängig verschwindet die Richtlinie wieder.

## Wann du es nicht nutzen solltest
Wenn du mit in Edge gespeicherten Karten bezahlst.

## Quellen
1. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies/paymentmethodqueryenabled
2. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies
