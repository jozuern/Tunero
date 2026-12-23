# Power Throttling aus

## Zusammenfassung
Windows führt Hintergrundprozesse nicht mehr im Stromsparmodus aus. Vor allem auf Laptops und CPUs mit Effizienzkernen relevant.

## So funktioniert es
Mit Power Throttling (in Windows: Leistungseinschränkung) stuft Windows Hintergrundarbeit als EcoQoS ein und versucht, sie sparsamer auszuführen, etwa mit niedrigerem Takt oder auf Effizienzkernen [1]. PowerThrottlingOff = 1 ist der Registry-Wert der Windows-Richtlinie „Leistungseinschränkung deaktivieren“ und schaltet das systemweit ab [2]. Steht der Windows-Energiemodus auf „Beste Leistung“, nimmt Windows ohnehin alle Apps vom Power Throttling aus [3].

## Warum es helfen kann
Programme, die neben einem Spiel laufen, etwa Voice-Chat, Overlays oder Streaming-Software, bremst Windows sonst unter Umständen aus, sobald sie den Fokus verlieren.

## Belege
Eine Messung der Wirkung auf Spiele haben wir nicht gefunden. Auf Desktops ohne Effizienzkerne hat Windows wenig zu drosseln. Auf hybriden CPUs und Laptops zeigt sich die Änderung daran, dass Hintergrund-Apps volle Geschwindigkeit behalten, nicht an mehr FPS im laufenden Spiel.

## Nachteile & Risiken
Höherer Stromverbrauch, besonders im Akkubetrieb. Nach dem Anwenden bittet Tunero um einen Neustart.

## Wann du es nicht nutzen solltest
Auf Desktops ohne Effizienzkerne bringt es nichts. Auf Laptops denk an die Akkulaufzeit.

## Quellen
1. https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-setprocessinformation
2. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-admx-power
3. https://learn.microsoft.com/en-us/windows-hardware/customize/desktop/customize-power-slider
