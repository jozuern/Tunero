# Ethernet-Geschwindigkeit auf automatische Aushandlung stellen

## Zusammenfassung
Stellt Geschwindigkeit und Duplex des Adapters zurück auf automatische Aushandlung, damit er sich mit der höchsten gemeinsamen Geschwindigkeit verbindet. Hilft bei Downloads, nicht beim Ping.

## So funktioniert es
Die App schreibt das Standard-Treiberschlüsselwort für Geschwindigkeit und Duplex (Wert 0 = automatische Aushandlung) [1] in die Einstellungen des Adapters und startet ihn neu, genau wie beim Ändern im Geräte-Manager. Die Verbindung bricht für einige Sekunden ab. Rückgängig stellt den vorherigen Wert wieder her.

## Warum es helfen kann
Eine feste Geschwindigkeit unter dem Maximum des Adapters bremst Downloads und Updates, sobald dein Internetanschluss oder dein lokales Netz schneller ist. Bei automatischer Aushandlung einigen sich Adapter und Router oder Switch auf die höchste Geschwindigkeit, die beide beherrschen [1].

## Belege
Automatische Aushandlung ist der Treiberstandard. Eine feste, niedrigere Geschwindigkeit begrenzt den Durchsatz absichtlich.

## Nachteile & Risiken
In seltenen Fällen klappt die Aushandlung mit einem alten Switch nicht, und die feste Geschwindigkeit war die Notlösung. Dann wird das Netzwerk langsamer oder fällt aus. Rückgängig stellt die feste Geschwindigkeit wieder her.

## Wann du es nicht nutzen solltest
Wenn jemand die Geschwindigkeit wegen eines fehlerhaften Switches bewusst festgelegt hat.

## Quellen
1. https://learn.microsoft.com/en-us/windows-hardware/drivers/network/enumeration-keywords
