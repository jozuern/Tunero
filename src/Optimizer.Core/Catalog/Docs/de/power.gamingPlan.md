# Gaming-Energiesparplan (auf Basis von „Höchstleistung“)

## Zusammenfassung
Legt den Plan „Tunero Gaming“ als Kopie von „Höchstleistung“ an und aktiviert ihn. Der Takt bleibt zwischen Lastspitzen höher. Ein neuer Plan übernimmt deine Zeiten für Bildschirm und Energiesparen.

## So funktioniert es
Tunero kopiert den eingebauten Plan „Höchstleistung“, gibt der Kopie einen eigenen Namen und aktiviert sie. Microsoft beschreibt „Höchstleistung“ als Plan mit maximaler Leistung, der dafür mehr Strom verbraucht [1]. Im Netzbetrieb hält er den Prozessor im höchsten Leistungszustand, während „Ausbalanciert“ ihn an den Bedarf anpasst. Der Takt bleibt also auch bei wenig Last hoch [2]. Deine anderen Pläne bleiben unverändert. „Höchstleistung“ hat eigene Zeiten (auf dem PC, den wir geprüft haben, geht er damit nie von selbst in den Energiesparmodus). Der neue Plan übernimmt deshalb, was du jetzt eingestellt hast: wann der Bildschirm ausgeht, wann der PC Energie spart oder in den Ruhezustand geht und was Netzschalter, Energiespartaste und Zuklappen tun. Gibt es den Plan schon, behält er seine Zeiten. Das gilt auch für einen Plan, den Tunero vor Version 2.0 angelegt hat: Er hat die Zeiten von „Höchstleistung“ bekommen. Deine eigenen wählst du unter **Windows anpassen**, **Energie und Standby**.

## Warum es helfen kann
In Spielen mit ungleichmäßiger Last muss der Prozessor nicht bei jeder Lastspitze erst hochtakten. Das kann die Frametimes etwas glätten.

## Belege
Gegenüber „Ausbalanciert“ sind die Unterschiede auf einem aktuellen Desktop meist klein, oft innerhalb der Messschwankung. Kommst du vom Plan „Energiesparmodus“, hängt der Gewinn vom Prozessor und vom Spiel ab.

## Nachteile & Risiken
Im Leerlauf höherer Verbrauch und höhere Temperatur. Die Einstellung „Energiemodus“ gibt es nur mit „Ausbalanciert“ oder davon abgeleiteten Plänen, sie verschwindet also, solange dieser Plan aktiv ist [3]. Nicht verfügbar auf Laptops, auf PCs mit Modern Standby (die erlauben nur „Ausbalanciert“ [1]) und auf Ryzen-X3D-Prozessoren mit zwei Chiplets.

## Wann du es nicht nutzen solltest
Nutzt du schon „Ultimative Leistung“, behalte nur einen der beiden Pläne.

## Quellen
1. https://learn.microsoft.com/en-us/windows/win32/power/power-policy-settings
2. https://learn.microsoft.com/en-us/windows-server/administration/performance-tuning/hardware/power/power-performance-tuning
3. https://learn.microsoft.com/en-us/windows-hardware/customize/desktop/customize-power-slider
