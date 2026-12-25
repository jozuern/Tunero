# Start: keine zuletzt hinzugefügten Apps (Home)

## Zusammenfassung
Start zeigt für dein Konto keine zuletzt installierten Apps mehr. Für Windows Home.

## So funktioniert es
Start kann Apps zeigen, die vor Kurzem installiert wurden [1]. Tunero setzt ShowRecentList = 0, den Wert hinter diesem Schalter in den Windows-Einstellungen [1]. Die Richtlinie dafür führt Microsoft nur für Pro, Enterprise und Education auf [2]. Ändert sich Start nicht sofort, melde dich ab und wieder an.

## Warum es helfen kann
Das Startmenü bleibt aufgeräumt, auch wenn Installer Hilfs-Apps mitbringen, die du nie startest.

## Belege
Microsoft dokumentiert den Wert zum Auslesen der Einstellung [1]. Das Schreiben haben wir unter Windows Home noch nicht getestet, deshalb ist der Tweak eine Vorschau. Kein Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
Neue Apps findest du in der vollständigen Liste oder über die Suche.

## Wann du es nicht nutzen solltest
Wenn du neue Apps aus der Liste der zuletzt hinzugefügten startest.

## Quellen
1. https://learn.microsoft.com/en-us/windows/apps/develop/settings/settings-common
2. https://learn.microsoft.com/de-de/windows/client-management/mdm/policy-csp-start
