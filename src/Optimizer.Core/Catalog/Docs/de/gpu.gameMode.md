# Spielmodus an

## Zusammenfassung
Stellt sicher, dass der Windows-Spielmodus an ist. Er gibt dem laufenden Spiel Vorrang und blockiert beim Spielen Treiberinstallationen und Neustart-Hinweise von Windows Update.

## So funktioniert es
Erkennt der Spielmodus ein Spiel, gibt Windows ihm bevorzugten Zugriff auf die Hardware [2] und hält Treiberinstallationen und Neustart-Benachrichtigungen von Windows Update zurück [1]. Seit dem Update vom Oktober 2018 ist er für alle Spiele standardmäßig an und hat einen Schalter in den Einstellungen [1]. Die App schaltet ihn wieder ein, falls er abgeschaltet wurde, und nutzt dafür die Registry-Werte hinter diesem Schalter. Microsoft dokumentiert diese Werte nicht. Solange der Spielmodus an ist und ein Spiel läuft, wechselt Windows außerdem in das Prozessor-Energieprofil „GameMode“, das PC-Hersteller anpassen können [3].

## Warum es helfen kann
Beim Spielen stören weniger Hintergrundarbeit und Update-Hinweise. Laut Microsoft kann das zu gleichmäßigeren FPS führen [1]. Bei Ryzen-9-X3D-Prozessoren mit zwei CCDs (7900X3D, 7950X3D, 9900X3D, 9950X3D) verlangt AMD den Spielmodus und die installierte Xbox Game Bar, weil der Treiber damit Spiele auf dem CCD mit dem zusätzlichen Cache hält [4][5][6].

## Belege
Microsoft schreibt, dass Spiele je nach Spiel und System besser laufen können, mit weniger schwankenden FPS, nennt aber keine Zahlen [1]. Für X3D-Prozessoren mit zwei CCDs hat TechSpot gezeigt, was passiert, wenn diese Zuteilung scheitert: Ein 7950X3D ohne die nötigen Updates war in allen getesteten Spielen langsamer als ein 7950X, und in Factorio legte er fast 80 % zu, sobald das Spiel auf dem Cache-CCD lief [7]. Das misst die ganze Kette (BIOS, Chipsatztreiber, Spielmodus, Game Bar) und nicht den Spielmodus allein, deshalb ist die Bewertung auf diesen Prozessoren situationsabhängig.

## Nachteile & Risiken
Selten läuft ein Spiel mit Spielmodus schlechter. Dann schaltest du ihn einfach wieder ab.

## Wann du es nicht nutzen solltest
Lass ihn an. Schalte ihn nur für ein Spiel ab, das damit schlechter läuft.

## Quellen
1. https://news.xbox.com/en-us/2018/10/02/latest-october-2018-windows-update-gaming-features-3/
2. https://learn.microsoft.com/en-us/previous-versions/windows/desktop/gamemode/game-mode-portal
3. https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/configure-processor-power-management-options
4. https://www.tomshardware.com/news/amd-ryzen-7000x3d-install-guide
5. https://www.techspot.com/review/2965-amd-ryzen-9-9950x3d/
6. https://www.notebookcheck.net/AMD-Ryzen-9-9950X3D-Review-Ryzen-7-9800X3D-levels-of-gaming-performance-and-power-efficiency-for-50-markup-over-the-Ryzen-9-9950X.976049.0.html
7. https://www.techspot.com/review/2636-amd-ryzen-9-7950x3d/
