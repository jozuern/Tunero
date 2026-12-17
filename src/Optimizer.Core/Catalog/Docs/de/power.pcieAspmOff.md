# PCIe-Verbindungsenergieverwaltung aus

## Zusammenfassung
Schaltet im Netzbetrieb die PCIe-Verbindungsenergieverwaltung (ASPM) aus, die Verbindungen bleiben im Leerlauf voll aktiv. Ein Vorteil in Spielen ist umstritten, der Leerlaufverbrauch steigt.

## So funktioniert es
ASPM schickt PCIe-Verbindungen (Grafikkarte, NVMe-SSD, Netzwerkkarte) im Leerlauf in Stromsparzustände. „Mittlere Energieeinsparungen“ wählt einen leichten, „Maximale Energieeinsparungen“ einen tieferen Zustand [1]. Wieder aus einem Stromsparzustand aufzuwachen kostet eine kurze Verzögerung. Tunero setzt den Wert für den Netzbetrieb auf „Aus“.

## Warum es helfen kann
Die Aufwachverzögerung ungenutzter Verbindungen entfällt.

## Belege
Uns ist keine Quelle bekannt, die eine Wirkung in Spielen zeigt, deshalb ist sie umstritten. Eine Verbindung geht nur im Leerlauf in einen Stromsparzustand [1], und eine GPU unter Last hält ihre Verbindung beschäftigt.

## Nachteile & Risiken
Etwas höherer Leerlaufverbrauch, vor allem bei mehreren PCIe-Geräten.

## Wann du es nicht nutzen solltest
Ohne konkretes Problem nicht nötig. Auf Laptops lässt du ASPM wegen der Akkulaufzeit besser eingeschaltet.

## Quellen
1. https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/pci-express-settings-link-state-power-management
