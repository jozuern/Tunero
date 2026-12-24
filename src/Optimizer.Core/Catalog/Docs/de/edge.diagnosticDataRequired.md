# Microsoft Edge: nur erforderliche Diagnosedaten

## Zusammenfassung
Edge sendet Microsoft nur die erforderlichen Diagnosedaten, die den Browser sicher und aktuell halten. Optionale Daten über Surfverhalten, besuchte Websites und Abstürze bleiben aus.

## So funktioniert es
Die Richtlinie DiagnosticData kennt drei Stufen: 0 aus, 1 erforderliche Daten, 2 optionale Daten [1]. Zu den optionalen Daten zählen die Nutzung des Browsers, besuchte Websites und Absturzberichte [1]. Die App setzt Stufe 1. Stufe 0 empfiehlt Microsoft nicht, deshalb nutzt die App sie nicht [1]. Ist Stufe 0 schon gesetzt, bleibt sie, und der Schalter steht auf an, denn Edge sendet dann noch weniger. Edge übernimmt die Änderung nach einem Neustart des Browsers [1].

## Warum es helfen kann
Weniger Daten über dein Surfen verlassen den PC. Die Einstellung betrifft Datenschutz und Komfort, Framerate und Latenz ändern sich nicht.

## Belege
Es ist eine Edge-Richtlinie, die Microsoft dokumentiert [1]. Anders als viele andere Edge-Richtlinien gilt sie auch für Profile mit Microsoft-Konto [1].

## Nachteile & Risiken
Microsoft bekommt weniger Absturzberichte von deinem PC und findet Fehler in Edge dadurch schwerer. Da es eine Richtlinie ist, meldet sich Edge im Menü und in den Einstellungen als „von deiner Organisation verwaltet“, und der passende Schalter in den Edge-Einstellungen ist gesperrt. Mit Rückgängig verschwindet die Richtlinie wieder.

## Wann du es nicht nutzen solltest
Wenn du Microsoft mit optionalen Daten helfen willst, Edge zu verbessern, oder Vorabversionen von Edge testest.

## Quellen
1. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies/diagnosticdata
