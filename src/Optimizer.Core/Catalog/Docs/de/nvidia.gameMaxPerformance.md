# NVIDIA: maximale Leistung für dieses Spiel bevorzugen

## Zusammenfassung
Stellt „Maximale Leistung bevorzugen“ nur im NVIDIA-Profil dieses Spiels ein: hoher Takt, solange es läuft, alles andere bleibt wie es ist. Ein Effekt auf die Frametimes ist noch nicht gemessen.

## So funktioniert es
NVIDIA speichert Einstellungen pro Spiel in Treiberprofilen [1]. Tunero schreibt den Energieverwaltungsmodus in das Profil, zu dem dieses Spiel gehört. „Maximale Leistung bevorzugen“ lässt die GPU bei den meisten 3D-Anwendungen mit voller Leistung laufen [2]. Hat der Treiber kein Profil für das Spiel, legt Tunero eines an, mit dem Namen „Tunero: “ und dem Dateinamen des Programms, das das Spiel zeichnet. Rückgängig machen stellt den vorherigen Wert des Profils wieder her oder entfernt die Einstellung, wenn es keinen gab.

## Warum es helfen kann
Im adaptiven Modus schaltet der Treiber die GPU auf eine niedrigere Leistungsstufe, wenn eine 3D-Anwendung weniger braucht [2]. In leichten oder CPU-limitierten Spielen kann die Grafikkarte so zwischen den Frames heruntertakten. Maximale Leistung soll das verhindern und damit ungleichmäßige Frametimes vermeiden.

## Belege
Die Wirkung hängt von der Situation ab. In anspruchsvollen Spielen läuft die Karte ohnehin mit vollem Takt. Eine Messung, die einen Effekt auf die Frametimes zeigt, gibt es noch nicht.

## Nachteile & Risiken
Mehr Stromverbrauch und Wärme, solange das Spiel läuft. Hat Tunero das Profil für das Spiel angelegt, löscht Rückgängig machen es wieder, solange es keine weiteren Einstellungen enthält.

## Wann du es nicht nutzen solltest
Auf Laptops im Akkubetrieb oder in Spielen, die die GPU ohnehin voll auslasten.

## Quellen
1. https://archive.docs.nvidia.com/gameworks/content/gameworkslibrary/coresdk/nvapi/group__drsapi.html
2. https://www.nvidia.com/content/Control-Panel-Help/vLatest/en-us/mergedProjects/nv3d/Manage_3D_Settings_(reference).htm
