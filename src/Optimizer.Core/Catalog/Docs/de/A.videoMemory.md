# Grafikspeicher

## Zusammenfassung
::: variant slowLink
{{gpu}} hat {{vram}} Grafikspeicher und eine langsame Anbindung. Braucht ein Spiel mehr, kann es stark ruckeln. Eine Stufe niedrigere Texturen helfen oft.
:::
::: variant memory
{{gpu}} hat {{vram}} Grafikspeicher, der PC {{memory}} RAM. Braucht ein Spiel von beidem mehr, kann es ruckeln. Eine Stufe niedrigere Texturen helfen oft.
:::
::: variant enough
::: status Ok
{{gpu}} hat {{vram}} Grafikspeicher, mehr als die 8 GB, die aktuelle Spiele zuerst füllen.
:::
:::
::: variant default
::: status Ok
{{gpu}} hat {{vram}} Grafikspeicher. Braucht ein Spiel mehr, federn die schnelle Anbindung und genug RAM das ab.
:::
::: status Unknown,Info,Unsupported
Wir konnten den Grafikspeicher deiner Grafikkarte oder ihre Anbindung nicht lesen. Der Task-Manager zeigt den Speicher unter Leistung > GPU.
:::
:::

## Warum das wichtig ist
Texturen und andere Daten eines Spiels liegen im Grafikspeicher. Braucht ein Spiel mehr, als die Karte hat, wandert der Rest über die PCIe-Verbindung in den RAM, und der ist viel langsamer. Die durchschnittliche Framerate kann noch gut aussehen, während die langsamsten Bilder viel schlechter werden. Unterhalb der Grenze merkst du nichts.

Wie viel das kostet, hängt vom Weg der Daten ab. TechSpot hat die GeForce RTX 5060 Ti, eine Karte mit 8 Lanes, mit 8 GB und mit 16 GB verglichen: In Spider-Man 2 war die größere mit PCIe 5.0 120 % schneller, mit PCIe 4.0 210 % und mit PCIe 3.0 592 % [1]. Auch der RAM zählt: Mit einer Radeon RX 9060 XT mit 8 GB verbesserten 32 GB statt 16 GB die 1-%-Lows im selben Spiel um mehr als 60 % [2]. Das sind Spiele und Einstellungen, die über 8 GB hinausgehen, nicht der Normalfall.

## Wie wir es erkennen
Wir lesen Grafikspeicher, Lanes und PCIe-Generation von Karte und Steckplatz sowie den eingebauten RAM aus Windows. Den Hinweis bekommst du bei einer Karte mit 8 GB oder weniger, wenn sie mit höchstens 8 Lanes an PCIe 4.0 oder älter läuft oder wenn der PC höchstens 16 GB RAM hat. Die aktuelle Generation sinkt im Leerlauf, deshalb zählt das Maximum von Karte und Steckplatz. Ob deine Spiele mehr brauchen, messen wir nicht.

## So behebst du es
::: variant slowLink,memory
1. Stelle im Spiel die **Texturqualität** eine Stufe niedriger. Viele Spiele zeigen an, wie viel Grafikspeicher die Einstellungen brauchen. Das kostet etwas Bildschärfe, aber kein Geld, und hilft oft am meisten.
2. Nutzt du DLSS, FSR oder XeSS, spart eine niedrigere Qualitätsstufe ebenfalls etwas Grafikspeicher.
3. Schließe beim Spielen Programme, die Grafikspeicher belegen, etwa Browser und Programme für bewegte Hintergründe. Der Task-Manager zeigt ihn unter Details in der Spalte **Dedizierter GPU-Speicher**.
::: if littleMemory
4. Ruckeln Spiele weiter, federt mehr RAM (32 GB) es ab. Prüfe vorher den Preis und ob Mainboard oder Laptop ihn aufnehmen.
:::
::: if olderSlot
Der Steckplatz kann nur eine ältere PCIe-Generation als die Karte. Das würde nur ein anderes Mainboard ändern. Die Schritte oben sind billiger.
:::
:::
::: variant enough,default
Nichts zu tun.
:::

## So prüfst du die Behebung
Spiele die Szene noch einmal, die geruckelt hat. Im Task-Manager sollte unter Leistung > GPU der **Dedizierte GPU-Speicher** unter seinem Maximum bleiben.

## Quellen
1. https://www.techspot.com/review/3004-nvidia-rtx-5060-ti-pcie-benchmark/
2. https://www.techspot.com/review/3076-how-much-ram-2026/
