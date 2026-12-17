# PCIe-Verbindungsenergieverwaltung aus

## Zusammenfassung
Schaltet im Netzbetrieb die PCIe-Verbindungsenergieverwaltung (ASPM) aus, die Verbindungen bleiben im Leerlauf voll aktiv. Ein Vorteil in Spielen ist umstritten, der Leerlaufverbrauch steigt.

## So funktioniert es
ASPM schickt PCIe-Verbindungen (Grafikkarte, NVMe-SSD, Netzwerkkarte) im Leerlauf in Stromsparzustände. „Mittlere Energieeinsparungen“ wählt einen leichten, „Maximale Energieeinsparungen“ einen tieferen Zustand [1]. Wieder aus einem Stromsparzustand aufzuwachen kostet eine kurze Verzögerung. In den Windows-Standardwerten nutzt „Ausbalanciert“ im Netzbetrieb „Mittlere Energieeinsparungen“, „Höchstleistung“ dagegen „Aus“. Tunero setzt den Wert für den Netzbetrieb auf „Aus“.

## Warum es helfen kann
Die Aufwachverzögerung ungenutzter Verbindungen entfällt.

## Belege
In Messungen zeigt sich in Spielen selten ein Unterschied. Eine GPU unter Last schickt ihre Verbindung ohnehin nicht in den Ruhezustand.

## Nachteile & Risiken
Etwas höherer Leerlaufverbrauch, vor allem bei mehreren PCIe-Geräten.

## Wann du es nicht nutzen solltest
Ohne konkretes Problem nicht nötig. Auf Laptops lässt du ASPM wegen der Akkulaufzeit besser eingeschaltet.

## Quellen
1. https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/pci-express-settings-link-state-power-management
