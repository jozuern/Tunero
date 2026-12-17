# Keine drahtlose Projektion auf diesen PC

## Zusammenfassung
Andere Geräte können ihren Bildschirm nicht mehr per Miracast auf diesen PC projizieren, und die Option lässt sich nicht einschalten. Pro, Enterprise und Education.

## So funktioniert es
Mit AllowProjectionToPC = 0 ist die Projektion auf diesen PC nicht erlaubt: Sie bleibt immer aus, und Benutzer können sie nicht einschalten [1]. Standardmäßig kann man vom Sperrbildschirm aus auf den PC projizieren [1].

## Warum es helfen kann
Der PC meldet sich bei Geräten in der Nähe nicht als drahtloser Bildschirm.

## Belege
Microsoft beschreibt die Richtlinie [1]. Sie hat keinen Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
Du kannst diesen PC nicht als drahtlosen Bildschirm für ein Smartphone oder einen anderen PC nutzen.

## Wann du es nicht nutzen solltest
Wenn du ein Smartphone oder Notebook auf diesen PC projizierst.

## Quellen
1. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-wirelessdisplay
