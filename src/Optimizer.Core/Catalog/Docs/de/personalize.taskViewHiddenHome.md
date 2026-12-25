# Taskleiste: Schaltfläche Aktive Anwendungen aus

## Zusammenfassung
Blendet die Schaltfläche Aktive Anwendungen (Task View) in der Taskleiste für dein Konto aus. Win+Tab öffnet die Ansicht weiterhin. Für Windows Home.

## So funktioniert es
In den Windows-Einstellungen lässt sich die Schaltfläche ein- und ausblenden. Tunero setzt ShowTaskViewButton = 0, den Wert hinter diesem Schalter [1]. Die Richtlinie dafür führt Microsoft nur für Pro, Enterprise und Education auf [2]. Ändert sich die Taskleiste nicht sofort, melde dich ab und wieder an.

## Warum es helfen kann
Mehr Platz in der Taskleiste für deine Apps.

## Belege
Microsoft nennt diesen Wert [1], aber in anderer Form als die Zahl, die Tunero schreibt. Die Zahl selbst ist nicht dokumentiert. Wir haben ihn noch nicht selbst unter Windows getestet, deshalb ist der Tweak eine Vorschau. Kein Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
Virtuelle Desktops öffnest du nur noch mit Win+Tab.

## Wann du es nicht nutzen solltest
Wenn du Aktive Anwendungen oder die virtuellen Desktops über die Schaltfläche öffnest.

## Quellen
1. https://learn.microsoft.com/en-us/windows/apps/develop/settings/settings-windows-11
2. https://learn.microsoft.com/de-de/windows/client-management/mdm/policy-csp-start
