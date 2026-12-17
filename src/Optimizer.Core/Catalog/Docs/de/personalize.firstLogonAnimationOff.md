# Keine Animation bei der ersten Anmeldung

## Zusammenfassung
Neue Benutzerkonten und die erste Anmeldung nach der Einrichtung überspringen die „Hallo“-Animation und landen direkt auf dem Desktop. Pro, Enterprise und Education.

## So funktioniert es
Die Richtlinie EnableFirstLogonAnimation legt fest, ob Benutzer bei ihrer ersten Anmeldung am Computer die Animation sehen [1]. Tunero setzt sie auf 0 [1].

## Warum es helfen kann
Praktisch, wenn du Konten für andere anlegst oder mit neuen Konten testest: Die erste Anmeldung läuft ohne die Animationsbildschirme.

## Belege
Microsoft beschreibt die Richtlinie [1]. Sie betrifft nur die erste Anmeldung eines Kontos und hat keinen Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
Keine, nur die Animation fehlt.

## Wann du es nicht nutzen solltest
Wenn du die Begrüßungsanimation magst.

## Quellen
1. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-windowslogon
