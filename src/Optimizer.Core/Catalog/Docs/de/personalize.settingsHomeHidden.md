# Einstellungen: keine Startseite

## Zusammenfassung
Blendet die Startseite der Einstellungen mit einer dokumentierten Richtlinie aus, sodass die Einstellungen gleich auf einer anderen Seite öffnen. Pro, Enterprise und Education.

## So funktioniert es
Die Richtlinie „Sichtbarkeit der Seite ‚Einstellungen‘“ blendet die Seiten aus, die in ihr stehen. Mit dem Wert hide:home verschwindet die Seite mit der Adresse ms-settings:home [1]. Microsoft führt die Richtlinie für Pro, Enterprise und Education auf [1]. Der Wert heißt SettingsPageVisibility und liegt unter SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer.

## Warum es helfen kann
Die Einstellungen öffnen ohne die Startseite und ihre Karten, direkt auf einer Unterseite.

## Belege
Dokumentierte Richtlinie [1]. Kein Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
Blendet ein anderes Programm oder ein Administrator mit dieser Richtlinie schon Seiten aus, ersetzt die Option diese Liste. Rückgängig machen stellt sie wieder her.

## Wann du es nicht nutzen solltest
Wenn du die Startseite der Einstellungen nutzt.

## Quellen
1. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-settings
