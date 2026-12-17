# Variable Refresh Rate für ältere Vollbildspiele

## Zusammenfassung
Ein G-SYNC-, FreeSync- oder Adaptive-Sync-Monitor folgt auch in DirectX-11-Vollbildspielen ohne eigene VRR-Unterstützung der Framerate. Standardmäßig aus.

## So funktioniert es
Mit Variable Refresh Rate (VRR) passt ein geeigneter Monitor, etwa mit AMD FreeSync, NVIDIA G-SYNC oder VESA DisplayPort Adaptive-Sync, seine Refresh-Rate an die Framerate an [1]. Die Windows-Einstellung „Variable Aktualisierungsrate“ schaltet das auch für DirectX-11-Vollbildspiele ein, die VRR nicht selbst unterstützen [1]. Sie ist standardmäßig aus und erscheint nur mit passenden Treibern und einem VRR-fähigen Monitor [2]. Die App ergänzt VRROptimizeEnable=1 in DirectXUserGlobalSettings und lässt die übrigen Einträge in diesem Wert unangetastet. Microsoft dokumentiert den Registry-Wert hinter dem Schalter nicht, aber die Anleitung [2] zeigt, was der Schalter schreibt. Solange kein Test auf einer echten Windows-Installation die Wirkung bestätigt, bleibt die Option eine Vorschau.

## Warum es helfen kann
Fällt die Framerate unter die Refresh-Rate, wartet der Monitor auf das nächste Bild, statt ein zerrissenes oder doppeltes zu zeigen.

## Belege
Microsoft beschreibt, was die Einstellung macht [1]. Ob du etwas davon merkst, hängt von Spiel und Monitor ab, deshalb ist die Wirkung situationsabhängig. VRR muss außerdem am Monitor und im Grafiktreiber eingeschaltet sein.

## Nachteile & Risiken
Ohne VRR-fähigen Monitor und Treiber bewirkt die Einstellung nichts [2]. Spiele mit eigener VRR-Unterstützung betrifft sie nicht [1].

## Wann du es nicht nutzen solltest
Wenn dein Monitor kein VRR kann oder du nur Spiele mit eigener VRR-Unterstützung spielst.

## Quellen
1. https://devblogs.microsoft.com/directx/navigating-the-redesigned-graphics-settings-page/
2. https://www.elevenforum.com/t/enable-or-disable-variable-refresh-rate-for-games-in-windows-11.12052/
