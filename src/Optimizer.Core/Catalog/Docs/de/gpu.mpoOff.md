# Multiplane Overlay (MPO) aus

## Zusammenfassung
Nur zur Fehlerbehebung: schaltet Multiplane Overlay mit dem von NVIDIA dokumentierten Registry-Wert ab, um Flackern oder schwarze Bildschirme in manchen Apps zu beheben. Kein Leistungsgewinn.

## So funktioniert es
Mit Multiplane Overlay setzt die Anzeigehardware mehrere Ebenen, etwa ein Video und den Desktop, selbst zusammen, statt das dem Desktop-Compositor zu überlassen. NVIDIA beschreibt das als Weg zu mehr Leistung und weniger Stromverbrauch [1]. Bei manchen Kombinationen aus Treiber und Monitor führt es zu Flackern. Die App setzt OverlayTestMode = 5 unter HKLM\SOFTWARE\Microsoft\Windows\Dwm, denselben Wert wie NVIDIAs mpo_disable.reg. Rückgängig löscht ihn wieder, wie NVIDIAs mpo_restore.reg [1]. Wirkt nach einem Neustart.

## Warum es helfen kann
Es beseitigt die Ursache von MPO-bedingtem Flackern und Einfrieren, falls du davon betroffen bist.

## Belege
NVIDIA dokumentiert diesen Wert für Windows 11 [1]. Microsoft dokumentiert ihn nicht. Ohne MPO-Probleme gibt es nichts zu gewinnen.

## Nachteile & Risiken
Der Compositor hat mehr zu tun, was den Stromverbrauch erhöhen kann, etwa bei der Videowiedergabe [1]. Neustart nötig.

## Wann du es nicht nutzen solltest
Wenn nichts flackert und keine schwarzen Blitze auftreten, brauchst du es nicht. Sonst aktualisiere zuerst Grafiktreiber und Windows: NVIDIA nennt verbesserte MPO-Unterstützung ab Treiber-Release 610 mit Windows-Build 26100.7705 oder 26200.7705 und neuer [1].

## Quellen
1. https://nvidia.custhelp.com/app/answers/detail/a_id/5157
