# Standortzugriff aus

## Zusammenfassung
Schaltet die Standortdienste für den ganzen PC ab (Richtlinie „Standort deaktivieren“). In den Einstellungen steht der Schalter dann auf Aus und ist gesperrt. Für Pro, Enterprise und Education.

## So funktioniert es
Tunero setzt die Richtlinie „Standort deaktivieren“ (DisableLocation = 1), mit der Microsoft den Standort auf einem Gerät abschalten lässt [2][4]. Windows und Apps bekommen dann keinen Gerätestandort mehr [1]. Unter Einstellungen > Datenschutz und Sicherheit > Standort stehen die Standortdienste und alle App-Berechtigungen auf Aus und lassen sich nicht ändern, solange die Richtlinie gesetzt ist. Ein Test unter Windows 11 26H2 zeigte das direkt nach dem Anwenden; nach dem Rückgängigmachen waren die Standortdienste wieder an. Den Einwilligungswert zu setzen, den die Einstellungen speichern, bringt unter Windows 11 26H2 nichts mehr: Windows speichert den Schalter an anderer Stelle und ignoriert diesen Wert. Home-Editionen sind ausgenommen, weil der Test unter Pro lief.

## Warum es helfen kann
Keine Standortabfragen im Hintergrund. Kein Effekt auf die Leistung.

## Belege
Eine Datenschutzeinstellung ohne Effekt auf die FPS.

## Nachteile & Risiken
Funktionen wie die automatische Zeitzone und „Mein Gerät suchen“ bekommen den Gerätestandort nicht mehr [1]. Manche Funktionen, etwa das Wetter in der Taskleiste, können weiter deine IP-Adresse nutzen, und bei einem Notruf geht dein Standort trotzdem raus [1]. Der WLAN-Band-Check in Tunero zeigt danach „unbekannt“, denn Windows gibt WLAN-Details nur an Apps weiter, die den Standort nutzen dürfen [3].

## Wann du es nicht nutzen solltest
Lass den Standort an, wenn du Apps oder Funktionen nutzt, die ihn brauchen.

## Quellen
1. https://support.microsoft.com/en-us/windows/windows-location-service-and-privacy-3a8eee0a-5b0b-dc07-eede-2a5ca1c49088
2. https://learn.microsoft.com/en-us/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services
3. https://learn.microsoft.com/en-us/windows/win32/nativewifi/wi-fi-access-location-changes
4. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-admx-sensors
