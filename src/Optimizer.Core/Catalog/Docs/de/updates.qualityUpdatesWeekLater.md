# Monatliche Updates später

## Zusammenfassung
Windows bietet die monatlichen Updates samt Sicherheitskorrekturen 7 Tage (oder so viele, wie du wählst) nach Erscheinen an. Erste Probleme sind dann bekannt. Pro, Enterprise und Education.

## So funktioniert es
Die Richtlinie „Beim Empfang von Qualitätsupdates auswählen“ lässt einen PC Qualitätsupdates um bis zu 30 Tage zurückstellen [1]. Tunero setzt DeferQualityUpdates = 1 und DeferQualityUpdatesPeriodInDays = 7 [1]. Du kannst auch eine andere Zahl von 1 bis 30 Tagen wählen; der Standard ist 0 [1]. Funktionsupdates haben eine eigene Richtlinie und sind nicht betroffen.

## Warum es helfen kann
Ein monatliches Update, das einen Treiber, ein Spiel oder einen Anti-Cheat stört, erreicht dich eine Woche später, wenn andere schon auf das Problem gestoßen sind.

## Belege
Microsoft beschreibt die Richtlinie [1]. Sie hat keinen Einfluss auf Framerate oder Latenz. Ob ein bestimmtes Monatsupdate ein Problem hat, ist situationsabhängig.

## Nachteile & Risiken
Auch Sicherheitskorrekturen kommen eine Woche später, eine bekannte Lücke bleibt also 7 Tage länger offen, mit einer höheren Zahl bis zu 30. Rückgängig entfernt die Richtlinie.

Solange die Richtlinie gesetzt ist, fehlt unter Einstellungen > System > Wiederherstellung der Punkt „Probleme mit Windows Update beheben“, der Windows neu installiert und alles behält [2]. Mach die Änderung vorher rückgängig, wenn du ihn brauchst.

## Wann du es nicht nutzen solltest
Wenn der PC sensible Daten verarbeitet, von anderen genutzt wird oder du Sicherheitskorrekturen am Erscheinungstag willst.

## Quellen
1. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-update
2. https://support.microsoft.com/de-de/Windows/Deployment/Install-Upgrade/fix-issues-by-reinstalling-the-current-version-of-windows
