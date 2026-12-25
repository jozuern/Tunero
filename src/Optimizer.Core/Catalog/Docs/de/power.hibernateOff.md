# Ruhezustand aus

## Zusammenfassung
Schaltet den Ruhezustand aus und löscht hiberfil.sys, deren Größe sich nach deinem Arbeitsspeicher richtet. Das gibt diesen Speicherplatz frei. Schaltet auch den Schnellstart aus.

## So funktioniert es
Tunero ruft powercfg /hibernate off auf [1]. Windows löscht die Ruhezustandsdatei und entfernt Ruhezustand und Schnellstart. Rückgängig ruft powercfg /hibernate on auf und gibt der Datei mit den von Microsoft beschriebenen Optionen wieder die Größe oder den Typ, den sie vorher hatte [1]. Hat eine Version vor 2.0 den Ruhezustand ausgeschaltet, weiß Tunero nicht, welche Größe oder welchen Typ die Datei hatte: Der Ruhezustand kommt dann mit der Größe zurück, die Windows wählt.

## Warum es helfen kann
Gibt den Platz der Ruhezustandsdatei auf dem Systemlaufwerk frei, was bei knappem Speicherplatz hilft. Schneller wird der PC dadurch nicht, und das Einschalten nach dem Herunterfahren dauert ohne Schnellstart länger [4].

## Belege
Kein Effekt auf die FPS.

## Nachteile & Risiken
Kein Ruhezustand und kein Schnellstart mehr. Ist der Akku eines Laptops leer, speichert Windows deine Arbeit und schaltet den Laptop aus [3]. Ohne Ruhezustand kann ungesicherte Arbeit dabei verloren gehen. Laptops mit Modern Standby wechseln außerdem nach einem festgelegten Akkuverbrauch im Standby in den Ruhezustand, damit der Akku beim Aufklappen nicht leer ist [2]. Deshalb ist der Tweak auf Laptops gesperrt. Dass Rückgängig eine selbst gewählte Größe oder den verkleinerten Typ wiederherstellt, ist bisher nur in einer Simulation getestet, nicht auf einem echten PC. Klappt es nicht, sagt das Ergebnis das, und der Ruhezustand ist mit der Größe an, die Windows wählt.

## Wann du es nicht nutzen solltest
Nicht auf Laptops und nicht, wenn du den Ruhezustand nutzt.

## Quellen
1. https://learn.microsoft.com/en-us/windows-hardware/design/device-experiences/powercfg-command-line-options
2. https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/adaptive-hibernate
3. https://support.microsoft.com/en-us/windows/shut-down-sleep-or-hibernate-your-pc-2941d165-7d0a-a5e8-c5ad-8c972e8e6eff
4. https://learn.microsoft.com/en-us/windows-hardware/drivers/kernel/distinguishing-fast-startup-from-wake-from-hibernation
