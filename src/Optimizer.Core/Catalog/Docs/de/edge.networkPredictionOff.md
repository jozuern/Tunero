# Microsoft Edge: keine Netzwerkvorhersage

## Zusammenfassung
Edge verbindet sich nicht mehr vorab mit möglichen nächsten Seiten und lädt nichts vor. Seiten öffnen eventuell etwas langsamer. Gilt nicht in Edge-Profilen mit privatem Microsoft-Konto.

## So funktioniert es
Die Richtlinie NetworkPredictionOptions steuert die DNS-Vorabauflösung, TCP- und SSL-Vorverbindungen und das Vorladen von Webseiten [1]. Die App setzt 2: keine Netzwerkvorhersage, auf keiner Art von Verbindung [1]. Laut Microsoft ignoriert Edge diese Richtlinie seit Version 116 in Profilen, die mit einem privaten Microsoft-Konto angemeldet sind [2]. Dort gilt weiter deine eigene Einstellung, auch wenn die App die Änderung als erledigt anzeigt.

## Warum es helfen kann
Edge baut keine Verbindung zu einer Seite auf, nur weil ein Link darauf irgendwo steht. Die Einstellung betrifft Datenschutz und Komfort, Framerate und Latenz ändern sich nicht.

## Belege
Es ist eine Edge-Richtlinie, die Microsoft dokumentiert [1].

## Nachteile & Risiken
Seiten aus Links oder Suchergebnissen fangen eventuell etwas später an zu laden. Da es eine Richtlinie ist, meldet sich Edge im Menü und in den Einstellungen als „von deiner Organisation verwaltet“, und der passende Schalter in den Edge-Einstellungen ist gesperrt. Mit Rückgängig verschwindet die Richtlinie wieder.

## Wann du es nicht nutzen solltest
Wenn dir schnelles Laden wichtiger ist als der Verzicht auf diese zusätzlichen Verbindungen.

## Quellen
1. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies/networkpredictionoptions
2. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies
