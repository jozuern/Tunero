# Widgets-Board aus

## Zusammenfassung
Schaltet das Widgets-Board mit Wetter und Nachrichten ab und nimmt seinen Knopf aus der Taskleiste. Ab Windows 11 26H2 und ab Pro.

## So funktioniert es
Das Widgets-Board öffnest du über die Taskleiste oder mit Windows+W, es zeigt Wetter, Nachrichten und andere Karten. Windows hat eine Richtlinie nur für dieses Board, DisableWidgetsBoard: Ist sie eingeschaltet, lässt es sich nicht mehr öffnen, und sein Knopf verschwindet aus der Taskleiste [1].

Tunero schreibt den Wert 0. Dass 0 für „aus“ steht, ist von Microsoft nicht dokumentiert, in der Beschreibung steht 1 [1]. Die Gruppenrichtlinienvorlage aus Windows 11 Build 26300 schreibt dagegen 0, wenn du die Richtlinie einschaltest, und danach richtet sich Windows auch: In einem VM-Test unter 26H2 Pro schaltete 0 das Board ab, 1 änderte nichts.

Das Board öffnet sich sofort nicht mehr, der Knopf verschwindet nach dem nächsten Anmelden. Microsoft führt die Richtlinie für Windows Insider Preview und für Pro, Enterprise und Education auf [1]. Tunero bietet sie ab 26H2 an, dort ist sie getestet. Anders als die Richtlinie für alle Widgets lässt sie sich auch setzen, während der User Choice Protection Driver (UCPD) von Windows läuft.

## Warum es helfen kann
Das Board und sein Newsfeed gehen nicht mehr aus Versehen auf, etwa wenn die Maus den Knopf in der Taskleiste streift.

## Belege
Microsoft beschreibt die Richtlinie [1], und der Test unter 26H2 Pro hat die Wirkung gezeigt. Keine veröffentlichte Messung zeigt einen Effekt auf FPS oder RAM.

## Nachteile & Risiken
Kein Wetter und keine Nachrichten mehr in der Taskleiste. Richtet sich ein späteres Windows nach der Beschreibung statt nach der Vorlage, wirkt die Änderung nicht mehr, und das Board ist wieder da. Rückgängig entfernt den Wert; der leere Richtlinienschlüssel kann bleiben, weil Windows ihn schützt.

## Wann du es nicht nutzen solltest
Wenn du das Widgets-Board nutzt.

## Quellen
1. https://learn.microsoft.com/de-de/windows/client-management/mdm/policy-csp-newsandinterests
