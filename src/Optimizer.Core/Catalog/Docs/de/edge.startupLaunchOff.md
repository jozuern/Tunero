# Microsoft Edge: nicht beim Windows-Start öffnen

## Zusammenfassung
Edge öffnet beim Start von Windows kein Fenster mehr von selbst, und die Einstellung dafür in Edge ist gesperrt. Wirkt ab Edge 153.

## So funktioniert es
Edge hat eine Einstellung, die den Browser beim Start von Windows sichtbar öffnet. Ab Werk ist sie aus, aber Edge blendet von Zeit zu Zeit ein Banner ein, das sie dir anbietet [1]. Die Richtlinie LaunchEdgeOnWindowsStartupEnabled = 0 sorgt dafür, dass Edge beim Windows-Start nie von selbst sichtbar aufgeht [1]. Sie gilt ab Edge 153, auch für Profile mit Microsoft-Konto, und wirkt nach einem Neustart von Edge [1].

## Warum es helfen kann
Nach dem Anmelden erscheint kein Browserfenster, auch wenn die Einstellung versehentlich eingeschaltet wurde. Hat sich Edge bisher bei jedem Start geöffnet, muss Windows in diesem Moment ein Programm weniger laden. Framerate und Latenz in Spielen ändern sich nicht.

## Belege
Microsoft dokumentiert die Edge-Richtlinie [1]. Eine Messung der Startzeit kennen wir nicht.

## Nachteile & Risiken
Du kannst Edge nicht mehr über seine eigenen Einstellungen beim Windows-Start öffnen lassen. Die Richtlinie betrifft nur das sichtbare Fenster: Edge-Prozesse, die ohne Fenster im Hintergrund laufen, sind eine eigene Einstellung. Weil es eine Richtlinie ist, zeigt Edge an, dass es von deiner Organisation verwaltet wird. Rückgängig entfernt sie wieder.

## Wann du es nicht nutzen solltest
Wenn Edge nach jedem Start von Windows aufgehen soll.

## Quellen
1. https://learn.microsoft.com/de-de/deployedge/microsoft-edge-policies/launchedgeonwindowsstartupenabled
