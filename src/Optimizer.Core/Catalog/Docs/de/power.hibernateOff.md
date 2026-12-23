# Ruhezustand aus

## Zusammenfassung
Schaltet den Ruhezustand aus und löscht hiberfil.sys, deren Größe einen Teil deines Arbeitsspeichers ausmacht. Das gibt diesen Speicherplatz frei. Schaltet auch den Schnellstart aus.

## So funktioniert es
Tunero ruft powercfg /hibernate off auf [1]. Windows löscht die Ruhezustandsdatei und entfernt Ruhezustand und Schnellstart. Rückgängig ruft powercfg /hibernate on auf und gibt der Datei mit den von Microsoft beschriebenen Optionen wieder die Größe oder den Typ, den sie vorher hatte [1].

## Warum es helfen kann
Gibt den Platz der Ruhezustandsdatei auf dem Systemlaufwerk frei, was bei knappem Speicherplatz hilft. Auf die Leistung hat das keinen Einfluss.

## Belege
Kein Effekt auf die FPS.

## Nachteile & Risiken
Kein Ruhezustand und kein Schnellstart mehr. Laptops mit Modern Standby wechseln nach einem festgelegten Akkuverbrauch im Standby in den Ruhezustand, damit der Akku beim Aufklappen nicht leer ist [2]. Dort ist der Tweak gesperrt. Dass Rückgängig eine selbst gewählte Größe oder den verkleinerten Typ wiederherstellt, ist bisher nur in einer Simulation getestet, nicht auf einem echten PC. Klappt es nicht, sagt das Ergebnis das, und der Ruhezustand ist mit der Größe an, die Windows wählt.

## Wann du es nicht nutzen solltest
Nicht auf Laptops mit Modern Standby und nicht, wenn du den Ruhezustand nutzt.

## Quellen
1. https://learn.microsoft.com/en-us/windows-hardware/design/device-experiences/powercfg-command-line-options
2. https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/adaptive-hibernate
