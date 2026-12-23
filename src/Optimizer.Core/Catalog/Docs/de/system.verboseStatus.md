# Ausführliche Statusmeldungen beim Starten und Herunterfahren

## Zusammenfassung
Windows zeigt beim Starten, Herunterfahren, An- und Abmelden, was es gerade tut, etwa auf welchen Dienst es wartet, statt „Bitte warten“.

## So funktioniert es
Die Richtlinie „Äußerst detaillierte Statusmeldungen anzeigen“ (VerboseStatus = 1) schaltet sehr ausführliche Statusmeldungen ein. Microsoft hat sie für fortgeschrittene Benutzer vorgesehen, die diese Informationen brauchen [1].

## Warum es helfen kann
Wenn Start oder Herunterfahren hängen, zeigt die Meldung, welcher Schritt so lange dauert.

## Belege
Microsoft beschreibt die Richtlinie [1]. Sie ändert nur den Text auf dem Bildschirm und hat keinen Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
Technische Meldungen statt der einfachen.

## Wann du es nicht nutzen solltest
Wenn die ausführlichen Meldungen andere Nutzer dieses PCs verwirren.

## Quellen
1. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-admx-logon
