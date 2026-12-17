# Hardwarebeschleunigte GPU-Planung (HAGS)

## Zusammenfassung
Die Grafikkarte plant ihre Arbeit selbst, statt dass ein CPU-Thread das übernimmt. Nötig für DLSS Frame Generation. Ohne Frame Generation ist kein messbarer Gewinn belegt.

## So funktioniert es
Seit WDDM 2.7 kann Windows den Großteil der GPU-Planung an einen eigenen Prozessor auf der Grafikkarte abgeben, statt sie in einem hoch priorisierten CPU-Thread zu erledigen [1]. Das nutzen nur Grafikkarten und Treiber, die es unterstützen. Der Wert HwSchMode = 2 schaltet es ein und wirkt nach einem Neustart. Es ist der Wert hinter dem Schalter „Hardwarebeschleunigte GPU-Planung“ unter Einstellungen > System > Bildschirm > Grafik. Microsoft dokumentiert den Wert selbst nicht. Unabhängige Anleitungen zeigen, dass 2 den Schalter einschaltet und 1 ihn ausschaltet [4][5].

## Warum es helfen kann
Auf NVIDIA-RTX-40- und -50-Karten funktioniert DLSS Frame Generation nur, wenn diese Einstellung an ist [2]. Ohne Frame Generation soll man die Änderung laut Microsoft gar nicht bemerken [1].

## Belege
Microsoft hat die Einstellung 2020 als optionale Funktion eingeführt und erwartet keine nennenswerte sichtbare Änderung [1]. NVIDIAs Anleitung zur Einbindung von Frame Generation nennt sie als Voraussetzung: Ist sie aus, steht Frame Generation nicht zur Verfügung [2]. Eine Messung, die beim normalen Rendern einen Gewinn zeigt, haben wir von keinem Hersteller gefunden.

## Nachteile & Risiken
Treten nach der Änderung Ruckler, schwarze Bildschirme oder Probleme mit Aufnahme- oder Overlay-Software auf, schalte es wieder ab. Auf Karten mit Frame Generation fällt dann auch Frame Generation weg.

## Wann du es nicht nutzen solltest
Auf Karten mit Frame Generation sollte es an bleiben. Auf anderen Karten ist kein Gewinn belegt. Intel-Arc-Karten der A-Serie unterstützen es nicht [3].

## Quellen
1. https://devblogs.microsoft.com/directx/hardware-accelerated-gpu-scheduling/
2. https://github.com/NVIDIA-RTX/Streamline/blob/main/docs/ProgrammingGuideDLSS_G.md
3. https://www.intel.com/content/www/us/en/support/articles/000056788/graphics.html
4. https://winaero.com/turn-on-or-off-hardware-accelerated-gpu-scheduling-in-windows-10/
5. https://itechtics.com/hardware-accelerated-gpu/
