# Keine Zeitgeber zur Aktivierung (Wake Timer)

## Zusammenfassung
Geplante Aufgaben, Wartung und Updates wecken den PC nicht mehr aus dem Energiesparmodus. Hilft, wenn sich der PC nachts von selbst einschaltet. Gilt für den aktiven Energiesparplan.

## So funktioniert es
Die Energieeinstellung „Zeitgeber zur Aktivierung zulassen“ legt fest, ob sich das System per Zeitgeber wecken lassen darf, etwa um Updates zu installieren [1]. Tunero setzt sie für Netz- und Akkubetrieb des aktiven Energiesparplans auf 0 (deaktiviert) [1]. Sonst plant Windows um 3 Uhr eine Regelwartung, die den PC über einen solchen Zeitgeber wecken kann [2].

## Warum es helfen kann
Der PC bleibt nachts im Energiesparmodus: keine Lüfter, kein Lärm, kein leerer Akku in der Tasche.

## Belege
Microsoft beschreibt die Energieeinstellung [1][2]. Kein Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
Wartung und Updates laufen erst, wenn du den PC das nächste Mal nutzt, direkt nach dem Aufwachen kann dann etwas mehr los sein. Aufgaben, die den PC wecken sollen, etwa Aufnahmen oder Backups, tun das nicht mehr.

## Wann du es nicht nutzen solltest
Wenn du geplante Aufgaben nutzt, die den PC wecken, etwa für Backups oder Aufnahmen.

## Quellen
1. https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/sleep-settings-automatically-wake-for-tasks
2. https://learn.microsoft.com/en-us/troubleshoot/windows-client/setup-upgrade-and-drivers/desktop-wakes-up-unexpectedly-from-sleep-hibernation
