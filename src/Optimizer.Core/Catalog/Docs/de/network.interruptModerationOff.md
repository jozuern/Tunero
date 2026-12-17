# Interrupt-Moderation aus (Experte)

## Zusammenfassung
Der LAN-Adapter meldet jedes Paket sofort, statt Pakete zu bündeln. Spart Mikrosekunden im PC, kostet CPU-Zeit. Umstritten.

## So funktioniert es
Mit Interrupt-Moderation wartet der Adapter kurz und meldet mehrere empfangene Pakete mit einem einzigen Interrupt [1]. Ist sie aus, löst jedes Paket einen eigenen Interrupt aus. Tunero ändert dafür das Standard-Schlüsselwort [2], aber nur, wenn der Treiber deines Adapters es anbietet, und startet den Adapter danach neu.

## Warum es helfen kann
Jedes empfangene Paket erreicht das Spiel etwas früher, nämlich um die Zeit, die der Adapter sonst abwartet [1]. Microsoft beziffert solche Verzögerungen im PC meist in Mikrosekunden [3].

## Belege
Ein Paket braucht zum Spielserver Millisekunden, und diese Einstellung verkürzt das nicht [3]. Der Gewinn ist daher viel kleiner als die normalen Ping-Schwankungen. Messungen, die einen Vorteil in Spielen zeigen, kennen wir nicht.

## Nachteile & Risiken
Jedes Paket löst einen Interrupt aus. Bei hohen Datenraten wie Downloads oder Streaming kostet das CPU-Zeit [3].

## Wann du es nicht nutzen solltest
Wenn du beim Spielen herunterlädst oder streamst.

## Quellen
1. https://learn.microsoft.com/en-us/windows-hardware/drivers/network/interrupt-moderation
2. https://learn.microsoft.com/en-us/windows-hardware/drivers/network/enumeration-keywords
3. https://learn.microsoft.com/en-us/windows-server/networking/technologies/network-subsystem/net-sub-performance-tuning-nics
