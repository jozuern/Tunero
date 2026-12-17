# Auto HDR an

## Zusammenfassung
Ältere DirectX-11- und -12-Spiele, die nur SDR ausgeben, zeigt Windows auf einem HDR-Bildschirm trotzdem in HDR. HDR selbst muss dafür an sein.

## So funktioniert es
Auto HDR erweitert Farbraum und Helligkeit von SDR-Spielen mit DirectX 11 oder 12 auf einem HDR-fähigen Bildschirm. Du findest den Schalter unter Einstellungen > System > Bildschirm > HDR [1]. Die App setzt dafür das Token AutoHDREnable in DirectXUserGlobalSettings, dem Wert, in dem auch der Schalter für die Optimierungen für Spiele im Fenstermodus steht. Microsoft beschreibt den Schalter [1], dokumentiert den Registry-Wert dahinter aber nicht. Die App schreibt denselben Wert, den Windows beim Umlegen des Schalters speichert. Solange kein Test auf einer echten Windows-Installation die Wirkung bestätigt, bleibt die Option eine Vorschau.

## Warum es helfen kann
Ältere Spiele sehen auf einem HDR-Monitor eher aus wie echte HDR-Spiele.

## Belege
Das ist eine Frage der Optik. Laut Microsoft schaltet Auto HDR auch die Optimierungen für Spiele im Fenstermodus ein [2]. DirectX-10- und -11-Spiele im Fenster geben ihr Bild dann anders aus. Auto HDR selbst braucht etwas GPU-Leistung, soll Spiele laut Microsoft aber nicht wesentlich ausbremsen [3]. Eine Messung der Framerate veröffentlicht Microsoft nicht.

## Nachteile & Risiken
Das Ergebnis hängt vom Spiel ab, manche wirken blass oder zu hell. Ohne HDR-Bildschirm oder bei ausgeschaltetem HDR ändert sich nichts.

## Wann du es nicht nutzen solltest
Wenn du keinen HDR-Bildschirm hast oder Spiele lieber im Originallook siehst.

## Quellen
1. https://support.microsoft.com/en-us/windows/hardware/display-graphics/use-auto-hdr-for-better-gaming-in-windows
2. https://support.microsoft.com/en-us/topic/3f006843-2c7e-4ed0-9a5e-f9389e535952
3. https://devblogs.microsoft.com/directx/auto-hdr-preview-for-pc-available-today/
