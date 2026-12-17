# Starttyp eines Dienstes ändern

## Zusammenfassung
Ändert, wann dieser Dienst startet: automatisch mit Windows, bei Bedarf (Manuell) oder nie (Deaktiviert).

## So funktioniert es
Tunero ändert den Starttyp über den Dienststeuerungs-Manager [1], so wie in der Konsole Dienste. Eine App oder ein Windows-Auslöser kann einen Dienst auf Manuell weiterhin starten. Rückgängig machen stellt den vorherigen Starttyp wieder her.

## Warum es helfen kann
Dienste, die mit Windows starten, belegen RAM und können im Hintergrund arbeiten. Bei Bedarf laufen sie nur, wenn etwas sie braucht.

## Belege
Die meisten Dienste nutzen im Leerlauf fast keine CPU-Zeit, deshalb lässt sich auf die Framerate meist kein Effekt messen.

## Nachteile & Risiken
Einen deaktivierten Dienst kann nichts mehr starten, auch kein Programm, das ihn braucht. Das kann Funktionen lahmlegen [1]. Manuell ist die sicherere Wahl.

## Wann du es nicht nutzen solltest
Bei Diensten, die du nicht kennst. Windows-Dienste, die Tunero nicht erklärt, sind schreibgeschützt. Deaktiviert gibt es nur für Dienste anderer Hersteller.

## Quellen
1. https://learn.microsoft.com/en-us/windows/win32/api/winsvc/nf-winsvc-changeserviceconfigw
