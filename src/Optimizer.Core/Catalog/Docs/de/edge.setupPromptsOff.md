# Microsoft Edge: keine Einrichtungs- und Standardbrowser-Hinweise

## Zusammenfassung
Überspringt die Einrichtungsseiten von Edge, das Angebot, bei jedem Start Daten aus einem anderen Browser zu importieren, und die Aufforderungen, Edge und Bing als Standard zu setzen.

## So funktioniert es
Es sind drei Edge-Richtlinien. HideFirstRunExperience blendet die Einrichtung beim ersten Start und den Begrüßungsbildschirm aus [1]. ImportOnEachLaunch = 0 stoppt das Angebot, beim Start Daten aus dem Standardbrowser zu importieren [2]. DefaultBrowserSettingsCampaignEnabled = 0 stoppt die Aufforderungen, Edge als Standardbrowser und Bing als Standardsuche zu setzen [3]. Alle drei gelten auch für Profile mit Microsoft-Konto [1][2][3].

## Warum es helfen kann
Weniger Unterbrechungen beim Öffnen von Edge, etwa nach einer frischen Windows-Installation oder einem Edge-Update.

## Belege
Es sind Edge-Richtlinien, die Microsoft dokumentiert [1][2][3]. Die Einstellung betrifft Datenschutz und Bedienung, Framerate und Latenz ändern sich nicht. Die ersten beiden greifen nach einem Neustart von Edge [1][2].

## Nachteile & Risiken
Edge führt dich nicht mehr durch die Einrichtung. Anmeldung, Synchronisierung und Import wählst du selbst in den Edge-Einstellungen. Da es Richtlinien sind, meldet sich Edge im Menü und in den Einstellungen als „von deiner Organisation verwaltet“, und der passende Schalter in den Edge-Einstellungen ist gesperrt. Mit Rückgängig verschwinden die Richtlinien wieder.

## Wann du es nicht nutzen solltest
Wenn du die Einrichtungsseiten von Edge willst, etwa um Favoriten aus einem anderen Browser zu übernehmen.

## Quellen
1. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies/hidefirstrunexperience
2. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies/importoneachlaunch
3. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies/defaultbrowsersettingscampaignenabled
