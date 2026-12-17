# Sperrbildschirm: keine Fakten und Tipps

## Zusammenfassung
Schaltet „Unterhaltsame Fakten, Tipps, Tricks und mehr auf dem Sperrbildschirm“ ab. Ein Sperrbildschirm mit Windows-Blickpunkt wechselt dabei auf Bild.

## So funktioniert es
Bei einem Bild oder einer Diashow als Sperrbildschirm-Hintergrund blendet die Option „Unterhaltsame Fakten, Tipps, Tricks und mehr auf dem Sperrbildschirm“ Inhalte von Microsoft ein [1]. Die Option gibt es nur bei Bild oder Diashow [2]. Die App setzt RotatingLockScreenOverlayEnabled und SubscribedContent-338387Enabled auf 0. Microsoft dokumentiert den Registry-Wert hinter dem Schalter nicht, aber die Anleitung [2] zeigt, was der Schalter schreibt. Ein Test auf einer echten Windows-11-Installation (26H2) hat die unten beschriebene Nebenwirkung gezeigt, deshalb bleibt die Option eine Vorschau.

## Warum es helfen kann
Ein ruhigerer Sperrbildschirm ohne Inhalte von Microsoft.

## Belege
Reine Geschmackssache, ohne Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
In einem Test unter Windows 11 26H2 hat die Änderung den Sperrbildschirm außerdem von Windows-Blickpunkt auf Bild umgestellt. Rückgängig hat Windows-Blickpunkt wieder eingeschaltet.

## Wann du es nicht nutzen solltest
Wenn dir die Tipps auf dem Sperrbildschirm gefallen oder du Windows-Blickpunkt nutzt.

## Quellen
1. https://support.microsoft.com/en-us/windows/experience/personalization/customize-the-lock-screen-in-windows
2. https://www.elevenforum.com/t/enable-or-disable-facts-tips-and-tricks-on-lock-screen-in-windows-11.7079/
