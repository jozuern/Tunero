# Funktionsupdates später

## Zusammenfassung
Windows bietet ein neues Funktionsupdate (die jährliche neue Version) erst nach 365 Tagen an, auf Wunsch früher. Monatliche Sicherheitsupdates kommen weiter. Pro, Enterprise und Education.

## So funktioniert es
Mit der Windows-Update-Richtlinie für Funktionsupdates kann ein PC das nächste Funktionsupdate im allgemeinen Kanal um bis zu 365 Tage zurückstellen [1]. Tunero setzt DeferFeatureUpdates = 1 und DeferFeatureUpdatesPeriodInDays = 365 [1]. Du kannst auch eine andere Zahl von 1 bis 365 Tagen wählen; der Standard ist 0 [1]. Qualitätsupdates mit den Sicherheitskorrekturen kommen wie gewohnt [1].

## Warum es helfen kann
Eine neue Windows-Version bekommst du erst, nachdem ein Jahr lang Fehler behoben wurden und Hersteller von Spielen, Treibern und Anti-Cheat Zeit hatten, sie zu unterstützen.

## Belege
Microsoft beschreibt die Richtlinie [1]. Sie hat keinen Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
Neue Windows-Funktionen kommen ein Jahr später oder nach so vielen Tagen, wie du wählst. Wenn der Support deiner Windows-Version endet, aktualisiere selbst. Rückgängig entfernt die Richtlinie.

Solange die Richtlinie gesetzt ist, fehlt unter Einstellungen > System > Wiederherstellung der Punkt „Probleme mit Windows Update beheben“, der Windows neu installiert und alles behält [2]. Mach die Änderung vorher rückgängig, wenn du ihn brauchst.

## Wann du es nicht nutzen solltest
Wenn du neue Windows-Funktionen früh willst oder eine Insider-Version nutzt (Vorabkanäle erlauben nur 14 Tage [1]).

## Quellen
1. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-update
2. https://support.microsoft.com/de-de/Windows/Deployment/Install-Upgrade/fix-issues-by-reinstalling-the-current-version-of-windows
