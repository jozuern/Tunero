# CPU-Turbo wiederherstellen

## Zusammenfassung
Setzt im aktiven Plan den maximalen Leistungszustand auf 100 % und den Leistungssteigerungsmodus auf den Windows-Standard. So erreicht die CPU wieder ihren Boost-Takt.

## So funktioniert es
Zwei Werte des aktiven Energiesparplans steuern den Boost: der maximale Leistungszustand des Prozessors (PROCTHROTTLEMAX), ein Prozentsatz der maximalen CPU-Leistung [2], und der Leistungssteigerungsmodus für Prozessoren (PERFBOOSTMODE). Steht der Modus auf „Deaktiviert“, geht der Prozessor nicht über seine Nennleistung hinaus [1]. Ein maximaler Leistungszustand unter 100 % begrenzt die Leistung, die Windows anfordert. Tunero setzt für den Netzbetrieb 100 % und den Modus 2, den auch die eingebauten Windows-Pläne nutzen. Je nach Prozessor heißt dieser Wert in Windows „Aggressiv“ oder „Aktiviert“ [1].

## Warum es helfen kann
Aktuelle CPUs laufen in Spielen über ihrem Basistakt. Ist der Boost gesperrt, verlieren CPU-limitierte Spiele FPS. GPU-limitierte Spiele verlieren weniger.

## Belege
Wie viel verloren geht, hängt vom Abstand zwischen Basis- und Boost-Takt ab und davon, ob die CPU das Spiel begrenzt. Du kannst es selbst prüfen: Ist der Boost gesperrt, steigt der Takt im Task-Manager unter Last nicht über den Basistakt.

## Nachteile & Risiken
Unter Last steigen Verbrauch und Temperatur. Das ist das normale Verhalten der CPU. Die Akku-Einstellung eines Laptops bleibt unverändert.

## Wann du es nicht nutzen solltest
Nur nötig, wenn der Scan den Turbo als abgeschaltet meldet. Hast du den Turbo absichtlich begrenzt (etwa wegen der Lautstärke), lass deine Einstellung.

## Quellen
1. https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/options-for-perf-state-engine-perfboostmode
2. https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/options-for-perf-state-engine-maxperformance
