# Microsoft Edge: keine Webdienste für Fehlerseiten

## Zusammenfassung
Lädt eine Seite nicht, fragt Edge keine Microsoft-Webdienste mehr nach ähnlichen Seiten oder einer Verbindungsprüfung. Gilt nicht in Edge-Profilen mit privatem Microsoft-Konto.

## So funktioniert es
AlternateErrorPagesEnabled = 0 verhindert, dass Edge ähnliche Seiten vorschlägt, wenn eine Webseite nicht gefunden wird [1]. ResolveNavigationErrorsUseWebService = 0 lässt Edge die Verbindung mit Windows-eigenen Schnittstellen prüfen, statt dafür einen Webdienst ohne Nutzdaten anzusprechen, etwa im WLAN von Hotels und Flughäfen [2]. Laut Microsoft ignoriert Edge diese Richtlinien seit Version 116 in Profilen, die mit einem privaten Microsoft-Konto angemeldet sind [3]. Dort gilt weiter deine eigene Einstellung, auch wenn die App die Änderung als erledigt anzeigt.

## Warum es helfen kann
Weniger Anfragen an Microsoft zu Adressen, die nicht funktioniert haben. Die Einstellung betrifft Datenschutz und Bedienung, Framerate und Latenz ändern sich nicht.

## Belege
Es sind Edge-Richtlinien, die Microsoft dokumentiert [1][2].

## Nachteile & Risiken
Edge erkennt Anmeldeseiten in Hotel- oder Flughafen-WLANs eventuell schlechter und schlägt bei vertippten Adressen nichts mehr vor. Da es Richtlinien sind, meldet sich Edge im Menü und in den Einstellungen als „von deiner Organisation verwaltet“, und der passende Schalter in den Edge-Einstellungen ist gesperrt. Mit Rückgängig verschwinden die Richtlinien wieder.

## Wann du es nicht nutzen solltest
Wenn du oft öffentliches WLAN mit Anmeldeseite nutzt.

## Quellen
1. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies/alternateerrorpagesenabled
2. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies/resolvenavigationerrorsusewebservice
3. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies
