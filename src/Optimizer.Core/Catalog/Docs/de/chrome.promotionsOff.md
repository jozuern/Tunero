# Google Chrome: keine Werbung für Funktionen und keine Preisverfolgung

## Zusammenfassung
Chrome zeigt keine Werbung in eigener Sache, etwa Seiten zum Anmelden oder zum Festlegen als Standard, und keine Preisverfolgung für Produkte.

## So funktioniert es
PromotionsEnabled = 0 beendet die Werbung von Chrome in eigener Sache, auch Begrüßungsseiten zum Anmelden, zum Festlegen als Standardbrowser und zu neuen Funktionen [1]. ShoppingListEnabled = 0 entfernt die Möglichkeit, den Preis eines Produkts auf der aktuellen Seite zu verfolgen [2]. Chrome liest die Richtlinien aus HKLM\SOFTWARE\Policies\Google\Chrome, auch auf PCs ohne Domäne [3].

## Warum es helfen kann
Weniger Hinweise und Angebote beim Surfen. Framerate und Latenz ändern sich nicht.

## Belege
Von Google beschriebene Chrome-Richtlinien [1][2].

## Nachteile & Risiken
Keine Preisalarme für Produkte. Weil es Richtlinien sind, zeigt Chrome an, dass es von deiner Organisation verwaltet wird, und die passenden Einstellungen sind gesperrt. Rückgängig entfernt die Richtlinien wieder.

## Wann du es nicht nutzen solltest
Wenn du in Chrome Preise verfolgst.

## Quellen
1. https://chromeenterprise.google/policies/#PromotionsEnabled
2. https://chromeenterprise.google/policies/#ShoppingListEnabled
3. https://support.google.com/chrome/a/answer/9131254?hl=en
