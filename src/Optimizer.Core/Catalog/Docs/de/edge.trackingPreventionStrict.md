# Microsoft Edge: strikte Tracking-Verhinderung

## Zusammenfassung
Setzt den Tracking-Schutz auf Streng: Edge blockiert die meisten Tracker auf allen Seiten, manche Seiten funktionieren dann nicht richtig. Gilt nicht in Edge-Profilen mit privatem Microsoft-Konto.

## So funktioniert es
Die Richtlinie TrackingPrevention hat vier Stufen: 0 aus, 1 einfach, 2 ausgewogen und 3 streng [1]. Ausgewogen blockiert schädliche Tracker und Tracker von Seiten, die du nicht besucht hast. Streng blockiert schädliche Tracker und die meisten Tracker auf allen Seiten, dafür funktionieren laut Microsoft Teile mancher Seiten nicht mehr [1]. Laut Microsoft ignoriert Edge diese Richtlinie seit Version 116 in Profilen, die mit einem privaten Microsoft-Konto angemeldet sind [2]. Dort gilt weiter deine eigene Einstellung, auch wenn die App die Änderung als erledigt anzeigt.

## Warum es helfen kann
Weniger Tracker können dir von Seite zu Seite folgen. Die Einstellung betrifft Datenschutz und Komfort, Framerate und Latenz ändern sich nicht.

## Belege
Es ist eine Edge-Richtlinie, die Microsoft dokumentiert [1].

## Nachteile & Risiken
Eingebettete Videos, Anmeldeschaltflächen oder Kommentarbereiche anderer Seiten können ausfallen. Die Stufe lässt sich in den Edge-Einstellungen nicht mehr für einzelne Websites senken. Da es eine Richtlinie ist, meldet sich Edge im Menü und in den Einstellungen als „von deiner Organisation verwaltet“, und der passende Schalter in den Edge-Einstellungen ist gesperrt. Mit Rückgängig verschwindet die Richtlinie wieder.

## Wann du es nicht nutzen solltest
Wenn Seiten, die du brauchst, mit der strengen Blockierung nicht mehr funktionieren. Ausgewogen ist die sicherere Wahl.

## Quellen
1. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies/trackingprevention
2. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies
