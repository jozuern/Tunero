# Keine Animation bei der ersten Anmeldung

## Zusammenfassung
Schaltet die „Hallo“-Animation bei der ersten Anmeldung eines Kontos aus. Microsoft-Konten werden dann auch nicht nach optionalen Diensten gefragt. Pro, Enterprise und Education.

## So funktioniert es
Die Richtlinie EnableFirstLogonAnimation legt fest, ob Benutzer bei ihrer ersten Anmeldung am Computer die Animation sehen [1]. Tunero setzt sie auf 0 [1].

## Warum es helfen kann
Praktisch, wenn du Konten für andere anlegst oder mit neuen Konten testest: Die Richtlinie stellt sicher, dass keines davon die Animation zeigt. Auf einem fertig eingerichteten PC bringt das vielleicht nichts: Laut Microsoft sehen später hinzugefügte Konten die Animation dort nicht, solange die Richtlinie nicht gesetzt ist [1].

## Belege
Microsoft beschreibt die Richtlinie [1]. Sie betrifft nur die erste Anmeldung eines Kontos und hat keinen Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
Auch die Abfrage zu optionalen Diensten fällt bei der ersten Anmeldung mit einem Microsoft-Konto weg [1].

## Wann du es nicht nutzen solltest
Wenn du die Begrüßungsanimation magst.

## Quellen
1. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-windowslogon
