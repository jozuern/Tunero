# Dateiübertragungen im Netzwerk: kein SMB-Throttling

## Zusammenfassung
Windows kopiert Dateien von Netzwerkfreigaben auch über Verbindungen mit hoher Latenz mit voller Geschwindigkeit. Kein Einfluss auf Spiele oder Downloads aus dem Internet.

## So funktioniert es
Der SMB-Client drosselt den Durchsatz auf Verbindungen mit hoher Latenz, damit es nicht zu Timeouts kommt. DisableBandwidthThrottling = 1 schaltet das ab und lässt mehr Durchsatz zu [1]. Microsoft nennt den Wert in der Anleitung zum Tuning des SMB-Clients und weist darauf hin, dass solche Einstellungen nicht zu jedem Computer passen [1].

## Warum es helfen kann
Dateien zu oder von einem NAS oder einem anderen PC lassen sich über VPN oder eine langsame Verbindung schneller kopieren.

## Belege
Microsoft beschreibt den Wert [1]. Er betrifft nur SMB-Dateiübertragungen, und in lokalen Netzen mit niedriger Latenz greift das Throttling selten.

## Nachteile & Risiken
Auf unzuverlässigen Verbindungen können Übertragungen in Timeouts laufen, die das Throttling verhindern soll.

## Wann du es nicht nutzen solltest
Wenn du keine Dateien übers Netzwerk kopierst oder Übertragungen danach abbrechen.

## Quellen
1. https://learn.microsoft.com/en-US/windows-server/administration/performance-tuning/role/file-server
