# Energiemodus: Beste Energieeffizienz

## Zusammenfassung
Setzt den Windows-Energiemodus (Einstellungen > System > Leistung) auf „Beste Energieeffizienz“. Der Prozessor bevorzugt Effizienz statt Tempo, das senkt Wärme und Lüfterlärm.

## So funktioniert es
Energiemodi sind Overlays auf dem Plan „Ausbalanciert“, die Hersteller und Windows auf Effizienz oder Leistung abstimmen [1]. Tunero wählt „Beste Energieeffizienz“ über die Windows-Schnittstelle für Energiemodi (PowerSetActiveOverlayScheme), die auch die Einstellungsseite nutzt. Microsoft dokumentiert diese Schnittstelle nicht. Den Modus gibt es nur mit dem Plan „Ausbalanciert“, deshalb gilt der Tweak nur dann.

## Warum es helfen kann
In diesem Modus lässt Windows den Prozessor weniger bereitwillig hohe Takte erreichen. Kurze Lastspitzen brauchen weniger Energie, der PC erzeugt weniger Wärme und die Lüfter drehen seltener hoch.

## Belege
Die Energiemodi sind von Microsoft dokumentiert [1]. Auf PCs ohne Akku bringt Windows keine eigenen Werte für die Modi mit; was ein Modus ändert, legen PC- oder CPU-Hersteller fest [1]. Auf manchen Desktops ändert dieser Modus deshalb wenig oder nichts.

## Nachteile & Risiken
Der PC reagiert träger und bringt in Spielen weniger Leistung. In den Gaming-Profilen meldet der Scan diesen Modus als Problem. Nur auf Desktop-PCs angeboten: Laptops haben getrennte Modi für Akku und Netzteil, die dieser Tweak nicht abdecken würde.

## Wann du es nicht nutzen solltest
Zum Spielen oder wenn du volle Geschwindigkeit brauchst. Auf Laptops stellst du den Energiemodus in den Einstellungen getrennt für Akku und Netzteil ein.

## Quellen
1. https://learn.microsoft.com/en-us/windows-hardware/customize/desktop/customize-power-slider
