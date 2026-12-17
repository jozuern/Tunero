# IPv4 vor IPv6 bevorzugen

## Zusammenfassung
Windows probiert IPv4 vor IPv6, wenn ein Server beides anbietet. IPv6 bleibt eingeschaltet. Microsoft empfiehlt das, statt IPv6 ganz abzuschalten.

## So funktioniert es
Normalerweise nimmt Windows IPv6-Adressen vor IPv4-Adressen [1]. Bit 0x20 des Registry-Werts DisabledComponents ändert die Standard-Präfixrichtlinie, sodass IPv4 zuerst drankommt [1]. Tunero setzt nur dieses Bit und lässt die übrigen Bits stehen. Wirkt nach einem Neustart [1].

## Warum es helfen kann
Hilft in Netzen oder bei Spielservern, bei denen die IPv6-Routen langsamer oder unzuverlässig sind.

## Belege
Läuft IPv6 gut, ändert sich nichts. Microsoft empfiehlt diesen Weg, statt IPv6 abzuschalten, denn das kann Windows-Funktionen stören [1].

## Nachteile & Risiken
Server, die nur eine IPv6-Adresse haben, erreichst du weiterhin über IPv6. Nur die Reihenfolge ändert sich.

## Wann du es nicht nutzen solltest
Nicht nötig, solange deine Verbindung keine IPv6-Probleme hat.

## Quellen
1. https://learn.microsoft.com/en-us/troubleshoot/windows-server/networking/configure-ipv6-in-windows
