# CPU-Boost aus (leiser und kühler)

## Zusammenfassung
Der Prozessor bleibt am Netzteil und im Akkubetrieb bei seinem Basistakt. Er wird weniger heiß und die Lüfter bleiben leiser, auf Kosten der Spitzenleistung.

## So funktioniert es
Boost lässt den Prozessor über seinen Nenntakt hinaus laufen, solange Temperatur und Energiebudget es erlauben [1]. Tunero setzt den „Leistungssteigerungsmodus für Prozessoren“ für Netz- und Akkubetrieb auf „Deaktiviert“ [1][2]. Die Einstellung ist in den Energieoptionen normalerweise ausgeblendet [1]. Rückgängig stellt beide bisherigen Werte wieder her.

## Warum es helfen kann
Boost-Takte brauchen eine höhere Spannung, daher steigt die Wärme stärker als die Geschwindigkeit. Ohne Boost erzeugt der Prozessor unter Last weniger Wärme, und die Lüfter haben weniger zu tun. In kleinen Gehäusen und dünnen Laptops ist das der direkteste Weg zu weniger Lärm.

## Belege
Die Einstellung ist von Microsoft dokumentiert [1]. Wie viel langsamer der PC wird, hängt vom Abstand zwischen Basis- und Boost-Takt deines Prozessors ab. Bei vielen Prozessoren liegt der Boost-Takt weit über dem Basistakt, deshalb verlieren Single-Thread-Aufgaben und Spiele spürbar.

## Nachteile & Risiken
Weniger Leistung in Spielen und bei aufwendigen Aufgaben. In den Gaming-Profilen meldet der Scan den Boost als abgeschaltet. In Büro und Älterer PC steht es dort nur als Hinweis, weil du es hier so gewählt hast. Nicht kombinierbar mit „CPU-Boost im Akkubetrieb aus“ oder „CPU-Turbo wiederherstellen“ (gleiche Einstellung).

## Wann du es nicht nutzen solltest
Zum Spielen, für Videoschnitt oder andere aufwendige Arbeit. Stört dich der Lärm nur in Spielen, ist ein FPS-Limit im Spiel das bessere Mittel.

## Quellen
1. https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/options-for-perf-state-engine-perfboostmode
2. https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/configure-processor-power-management-options
