# USB-3-Geräte mit USB-2-Geschwindigkeit
::: status Ok,Unknown,Unsupported
# Geschwindigkeit von USB-3-Geräten
:::

## Zusammenfassung
::: status Info
::: if one
{{names}} kann USB 3, läuft aber nur mit USB-2-Geschwindigkeit. Ein anderer Anschluss oder ein anderes Kabel kann das Kopieren deutlich beschleunigen.
:::
::: ifnot one
{{count}} Geräte können USB 3, laufen aber nur mit USB-2-Geschwindigkeit: {{names}}. Ein anderer Anschluss oder ein anderes Kabel kann das Kopieren deutlich beschleunigen.
:::
:::
::: status Ok
Kein USB-3-Gerät wird auf USB-2-Geschwindigkeit gebremst.
:::
::: status Unknown,Unsupported,Problem
Wir konnten nicht lesen, wie schnell die USB-Geräte laufen.
:::

## Warum das wichtig ist
USB 3 überträgt bis zu 5 Gbit/s, USB 2 bis zu 480 Mbit/s [1]. Das merkst du bei einer externen Festplatte, einem Kartenleser oder einer Capture-Karte. Bei Geräten, die wenig Daten senden, macht es keinen Unterschied, beim Laden auch nicht.

## Wie wir es erkennen
Wir fragen die USB-Hubs dieses PCs, wie schnell jedes angeschlossene Gerät läuft und ob es USB 3 kann [2]. Die Hubs selbst und fest eingebaute Geräte lassen wir weg.

## So behebst du es
::: status Info
1. Wenn dich das Tempo stört, steck das Gerät an einen anderen Anschluss. USB-3-Anschlüsse sind innen oft blau oder mit SS markiert [1]. Probiere bei einem Desktop-PC die Anschlüsse auf der Rückseite.
2. Nimm ein anderes Kabel. Ein USB-2-Kabel passt auch, hält das Gerät aber auf USB-2-Geschwindigkeit. Ein beschädigtes USB-3-Kabel kann dieselbe Wirkung haben [1].
3. Hängt ein Hub oder ein Dock dazwischen, schließ das Gerät direkt am PC an: Hinter einem USB-2-Hub läuft jedes Gerät mit USB-2-Geschwindigkeit [1].
:::
::: status Ok,Unknown,Unsupported
Nichts zu tun.
:::

## So prüfst du die Behebung
Starte den Scan erneut. Das Gerät sollte nicht mehr mit USB-2-Geschwindigkeit in der Liste stehen.

## Quellen
1. https://learn.microsoft.com/en-us/windows-hardware/drivers/usbcon/usb-faq--introductory-level
2. https://learn.microsoft.com/en-us/windows-hardware/drivers/ddi/usbioctl/ns-usbioctl-_usb_node_connection_information_ex_v2_flags
