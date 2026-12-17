# Microsoft Edge: kein Dienst zum Ordnen von Tabs

## Zusammenfassung
Edge schickt keine URLs und Titel deiner Tabs mehr an seinen Dienst, der Tabgruppen und Gruppennamen vorschlägt. Gilt nicht in Edge-Profilen mit privatem Microsoft-Konto.

## So funktioniert es
Wenn du eine Tabgruppe anlegst oder Funktionen zum Gruppieren ähnlicher Tabs nutzt, schickt Edge URLs, Seitentitel und bestehende Gruppen an seinen Dienst zum Ordnen von Tabs [1]. Mit der Richtlinie TabServicesEnabled = 0 gehen keine Daten mehr raus, und die Vorschläge fallen weg [1]. Laut Microsoft ignoriert Edge diese Richtlinie seit Version 116 in Profilen, die mit einem privaten Microsoft-Konto angemeldet sind [2]. Dort gilt weiter deine eigene Einstellung, auch wenn die App die Änderung als erledigt anzeigt.

## Warum es helfen kann
Deine offenen Tabs bleiben auf dem PC. Die Einstellung betrifft Datenschutz und Bedienung, Framerate und Latenz ändern sich nicht.

## Belege
Es ist eine Edge-Richtlinie, die Microsoft dokumentiert [1].

## Nachteile & Risiken
Keine automatischen Gruppennamen und keine Vorschläge zum Gruppieren ähnlicher Tabs. Da es eine Richtlinie ist, meldet sich Edge im Menü und in den Einstellungen als „von deiner Organisation verwaltet“, und der passende Schalter in den Edge-Einstellungen ist gesperrt. Mit Rückgängig verschwindet die Richtlinie wieder.

## Wann du es nicht nutzen solltest
Wenn du Edge deine Tabs gruppieren lässt.

## Quellen
1. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies/tabservicesenabled
2. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies
