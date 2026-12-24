# DLSS-Modell K statt des Modells von 4.5

## Zusammenfassung
Setzt das DLSS-Modell K überall dort, wo der NVIDIA-Treiber ein neueres erzwingt. Auf GeForce RTX 20 und 30 bringt das FPS zurück. Das Bild des neueren Modells ist oft besser.

## So funktioniert es
Die NVIDIA App speichert das DLSS-Modell, das sie erzwingt, in den Profilen des Treibers: eines für alle Spiele und eines pro Spiel. Tunero schreibt über NVIDIAs Schnittstelle für Treibereinstellungen das Preset K in die Profile, in denen jetzt Preset L, M oder das neueste steht [3]. Andere Profile und die Dateien der Spiele bleiben, wie sie sind. Rückgängig machen schreibt das vorherige Preset zurück.

## Warum es helfen kann
Die Modelle von DLSS 4.5 nutzen ein Zahlenformat (FP8), das diese Karten nicht direkt berechnen können. Laut NVIDIA kosten sie dort mehr Leistung, und wer so eine Karte hat, bleibt womöglich lieber bei Modell K [1].

## Belege
TechSpot hat Modell M und Modell K auf einer GeForce RTX 3090 in drei Spielen verglichen: Mit Modell M waren es 10 bis 26 % weniger FPS in 4K und 6 bis 17 % weniger in 1440p. Für diese Karten empfiehlt der Artikel K [2]. Ob die NVIDIA App den geänderten Wert sofort anzeigt, ist auf so einer Karte noch nicht bestätigt. Deshalb trägt die Behebung das Abzeichen „Vorschau“.

## Nachteile & Risiken
Modell K zeigt in manchen Szenen mehr Schlieren und Flimmern als die neueren Modelle [2]. Ein laufendes Spiel behält sein Modell, bis es neu startet.

## Wann du es nicht nutzen solltest
Wenn dir das Bild des neueren Modells gefällt und die Framerate hoch genug ist, oder auf RTX 40 und neuer, wo der Verlust klein ist [2].

## Quellen
1. https://www.nvidia.com/en-us/geforce/news/dlss-4-5-super-resolution-available-now/
2. https://www.techspot.com/article/3080-nvidia-dlss-45-vs-dlss-4/
3. https://github.com/NVIDIA/nvapi/blob/main/NvApiDriverSettings.h
