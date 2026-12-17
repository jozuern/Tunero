# Microsoft Edge: keine Browser-Anmeldung

## Zusammenfassung
Edge meldet sich nicht mehr bei einem Microsoft-Konto an, weder automatisch mit deinem Windows-Konto noch manuell. Die Synchronisierung von Favoriten und Kennwörtern endet.

## So funktioniert es
BrowserSignin = 0 sperrt die Anmeldung im Browser, Kontodienste wie Synchronisierung und Single Sign-on stehen dann nicht mehr zur Verfügung [1]. ImplicitSignInEnabled = 0 verhindert, dass Edge dich anhand deiner Windows-Anmeldung automatisch anmeldet [2]. Beide gelten nach einem Neustart von Edge für alle Profile [1][2].

## Warum es helfen kann
Edge bleibt ein lokaler Browser ohne Microsoft-Konto, auch wenn Windows eines nutzt.

## Belege
Es sind Edge-Richtlinien, die Microsoft dokumentiert [1][2]. Die Einstellung betrifft Datenschutz und Bedienung, Framerate und Latenz ändern sich nicht.

## Nachteile & Risiken
Favoriten, Kennwörter, Verlauf und offene Tabs werden nicht mehr zwischen deinen Geräten synchronisiert, und Seiten, die die Anmeldung über Edge nutzen, fragen selbst nach deinen Daten. Da es Richtlinien sind, meldet sich Edge im Menü und in den Einstellungen als „von deiner Organisation verwaltet“, und der passende Schalter in den Edge-Einstellungen ist gesperrt. Mit Rückgängig verschwinden die Richtlinien wieder.

## Wann du es nicht nutzen solltest
Wenn du Edge zwischen Geräten synchronisierst oder dein Arbeitskonto in Edge nutzt.

## Quellen
1. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies/browsersignin
2. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies/implicitsigninenabled
