# Windows-Apps: keine Sprachaktivierung

## Zusammenfassung
Windows-Apps (Apps aus dem Store und andere App-Pakete) lassen sich nicht mehr per Sprache starten, auch nicht am Sperrbildschirm. Desktopprogramme sind nicht betroffen. Pro, Enterprise und Education.

## So funktioniert es
Stehen die Richtlinien LetAppsActivateWithVoice und LetAppsActivateWithVoiceAboveLock auf „Verweigern erzwingen“ (2), lassen sich Windows-Apps nicht mehr per Sprache aktivieren, auch nicht bei gesperrtem PC. Der passende Schalter unter Einstellungen > Datenschutz und Sicherheit ist dann gesperrt [1][2]. Desktopprogramme wie die meisten Spiele, Launcher und Browser sind nicht betroffen. Eine App, die gerade offen ist, merkt die Änderung erst nach einem Neustart [1].

## Warum es helfen kann
Apps, die diese Funktion nicht bekommen sollen, haben keinen Zugriff mehr darauf, egal welche Berechtigungen sie bei der Installation anfordern.

## Belege
Microsoft beschreibt die Richtlinien [1] und führt sie für Pro, Enterprise und Education auf [1]. Auch die Anleitung zu Windows-Verbindungen nennt sie [2]. Eine reine Datenschutzeinstellung, ohne Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
Sprachassistenten aus dem Store reagieren nicht mehr auf ihr Aktivierungswort. Der Schalter in den Einstellungen bleibt gesperrt, bis du die Änderung rückgängig machst.

## Wann du es nicht nutzen solltest
Wenn eine Windows-App, die du nutzt, per Sprache startbar sein muss, auch bei gesperrtem PC.

## Quellen
1. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-privacy
2. https://learn.microsoft.com/en-us/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services
