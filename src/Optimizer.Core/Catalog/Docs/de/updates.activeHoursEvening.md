# 18 Stunden am Tag keine Update-Neustarts

## Zusammenfassung
Windows startet von 8 bis 2 Uhr nachts, oder in 18 Stunden deiner Wahl, nicht von selbst für Updates neu. So bricht kein Spiel am Abend ab. Pro, Enterprise und Education.

## So funktioniert es
Nach einem Update startet Windows außerhalb der Nutzungszeit neu, die standardmäßig von 8 bis 17 Uhr geht [1]. Die Richtlinie „Automatischen Neustart nach Updates während der Nutzungszeit deaktivieren“ legt die Nutzungszeit fest. Tunero setzt SetActiveHours = 1, ActiveHoursStart = 8 und ActiveHoursEnd = 2 [1]. Länger als 18 Stunden darf die Nutzungszeit nicht sein [1][2]. Du kannst auch einen anderen Beginn von 0 bis 23 Uhr wählen, das Ende liegt immer 18 Stunden später. Updates lädt und installiert Windows weiter wie gewohnt; nur der automatische Neustart wartet bis zum Ende.

## Warum es helfen kann
Mit der Standardzeit kann ein automatischer Neustart am Abend kommen, wenn die meisten spielen. Mit der Richtlinie rückt er in die Nacht.

## Belege
Microsoft beschreibt die Richtlinie [1][2]. Sie hat keinen Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
Solange die Richtlinie gesetzt ist, gilt die Nutzungszeit, die du in den Einstellungen gewählt hast, nicht mehr [2]. Updates brauchen weiter einen Neustart, um zu wirken: Der PC muss außerhalb dieser Zeit an sein, oder du startest selbst neu [2]. Rückgängig entfernt die Richtlinie.

## Wann du es nicht nutzen solltest
Wenn du Windows die Nutzungszeit aus deinem Verhalten bestimmen lassen willst.

## Quellen
1. https://learn.microsoft.com/en-us/windows/deployment/update/waas-restart
2. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-update
