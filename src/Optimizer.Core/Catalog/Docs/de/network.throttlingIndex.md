# Network Throttling aus (NetworkThrottlingIndex)

## Zusammenfassung
Hebt eine Paketgrenze auf, die MMCSS bei Audio- oder Videowiedergabe für Netzwerkverkehr setzte (für Windows Vista dokumentiert). Unter Windows 11 unbelegt. Wirkung umstritten.

## So funktioniert es
In Windows Vista ließ der Multimedia Class Scheduler Service (MMCSS) den Netzwerkstapel während einer Multimedia-Wiedergabe höchstens 10 empfangene Pakete pro Millisekunde weitergeben, damit die Netzwerkverarbeitung den Ton nicht stört [1]. NetworkThrottlingIndex legt diese Grenze fest, 0xFFFFFFFF hebt sie auf [2]. Die aktuelle Microsoft-Dokumentation zu MMCSS erwähnt den Wert nicht [3]. Ob Windows 11 die Grenze noch anwendet, ist daher unbelegt. Für aktuelle Windows-Versionen ist der Wert nicht dokumentiert, deshalb ist die Option eine Vorschau. Wirkt nach einem Neustart.

## Warum es helfen kann
Ist die Grenze aktiv, bremst sie schnelle Übertragungen mit vielen Paketen pro Sekunde, etwa große Dateien im lokalen Netz, während Musik läuft.

## Belege
Die einzige Beschreibung von Microsoft ist ein Artikel von 2007 über Windows Vista. Demnach blieb Internetverkehr selbst bei den schnellsten Anschlüssen dieser Zeit unter der Grenze [1]. Messungen unter Windows 11 oder mit Wirkung in Spielen kennen wir nicht.

## Nachteile & Risiken
Microsoft hat die Grenze eingeführt, weil starker Netzwerkverkehr in Tests auf PCs mit nur einem CPU-Kern zu Aussetzern bei Audio und Video führte [1]. Ohne sie kann das auf langsamer Hardware wieder passieren.

## Wann du es nicht nutzen solltest
Für Online-Spiele nicht nötig. Knackt der Ton nach dem Anwenden bei großen Downloads, mach die Änderung rückgängig.

## Quellen
1. https://learn.microsoft.com/en-us/archive/blogs/markrussinovich/vista-multimedia-playback-and-network-throughput
2. https://support.tibco.com/s/article/Tibco-KnowledgeArticle-Article-38041
3. https://learn.microsoft.com/en-us/windows/win32/procthread/multimedia-class-scheduler-service
