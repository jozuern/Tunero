# Windows-Apps: keine Bewegungsdaten

## Zusammenfassung
Windows-Apps (Apps aus dem Store und andere App-Pakete) können nicht mehr Bewegungsdaten lesen. Desktopprogramme sind nicht betroffen. Pro, Enterprise und Education.

## So funktioniert es
Steht die Richtlinie LetAppsAccessMotion auf „Verweigern erzwingen“ (2), kommen Windows-Apps nicht mehr an Bewegungsdaten. Der passende Schalter unter Einstellungen > Datenschutz und Sicherheit ist dann gesperrt [1][2]. Desktopprogramme wie die meisten Spiele, Launcher und Browser sind nicht betroffen. Eine App, die gerade offen ist, merkt die Änderung erst, wenn du sie schließt und neu startest [1].

## Warum es helfen kann
Apps, die diese Funktion nicht bekommen sollen, haben keinen Zugriff mehr darauf, egal welche Berechtigungen sie bei der Installation anfordern.

## Belege
Microsoft beschreibt die Richtlinie [1] und führt sie für Pro, Enterprise und Education auf [1]. Auch die Anleitung zu Windows-Verbindungen nennt sie [2]. Eine reine Datenschutzeinstellung, ohne Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
Fitness- oder Lagefunktionen von Store-Apps, die Bewegungssensoren nutzen, funktionieren nicht mehr. Der Schalter in den Einstellungen bleibt gesperrt, bis du die Änderung rückgängig machst.

## Wann du es nicht nutzen solltest
Wenn eine Windows-App, die du nutzt, Bewegungsdaten lesen muss.

## Quellen
1. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-privacy
2. https://learn.microsoft.com/en-us/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services
