# NVIDIA-Energieverwaltung: maximale Leistung bevorzugen (global)

## Zusammenfassung
Hält die Grafikkarte bei den meisten 3D-Anwendungen auf maximaler Leistung. Soll Frametimes in leichten Spielen glätten (nicht gemessen), erhöht den Stromverbrauch. Pro Spiel ist meist besser.

## So funktioniert es
Bei geringer Last senkt der Treiber normalerweise den Grafiktakt. „Maximale Leistung bevorzugen“ im globalen Profil sagt ihm, dass er die GPU bei den meisten 3D-Anwendungen mit voller Leistung laufen lassen soll [1]. Tunero schreibt den Wert aus NVIDIAs Header-Datei der Treibereinstellungen über die Schnittstelle für Treibereinstellungen [2].

## Warum es helfen kann
Im adaptiven Modus schaltet der Treiber die GPU auf eine niedrigere Leistungsstufe, wenn eine 3D-Anwendung weniger braucht [1]. In leichten oder älteren Spielen kann die Karte so zwischen den Frames heruntertakten. Maximale Leistung soll die ungleichmäßigen Frametimes vermeiden, die entstehen, während sie wieder hochtaktet.

## Belege
Die Wirkung hängt von der Situation ab. In anspruchsvollen Spielen läuft die Karte ohnehin mit vollem Takt, dort ändert sich nichts. Eine Messung, die einen Effekt auf die Frametimes zeigt, gibt es noch nicht.

## Nachteile & Risiken
Mehr Stromverbrauch, Wärme und Lüftergeräusch, auch bei Browsern oder Launchern mit 3D-Beschleunigung.

## Wann du es nicht nutzen solltest
Nimm lieber die Variante pro Spiel auf der Seite Spiele, in der Zeile des Spiels. Sie betrifft nur die Spiele, die du auswählst.

## Quellen
1. https://www.nvidia.com/content/Control-Panel-Help/vLatest/en-us/mergedProjects/nv3d/Manage_3D_Settings_(reference).htm
2. https://github.com/NVIDIA/nvapi/blob/main/NvApiDriverSettings.h
