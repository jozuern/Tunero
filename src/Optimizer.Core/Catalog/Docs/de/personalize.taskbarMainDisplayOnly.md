# Taskleiste nur auf dem Hauptbildschirm

## Zusammenfassung
Bei mehreren Bildschirmen zeigt nur der Hauptbildschirm eine Taskleiste. Die anderen bleiben frei für ein Spiel, ein Video oder ein Fenster in voller Größe.

## So funktioniert es
Windows kann auf jedem angeschlossenen Bildschirm eine eigene Taskleiste zeigen [2]. Tunero setzt MMTaskbarEnabled = 0, den Wert hinter dieser Auswahl [1]. Verschwinden die anderen Taskleisten nicht sofort, melde dich ab und wieder an.

## Warum es helfen kann
Ein zweiter Bildschirm, auf dem den ganzen Tag ein Stream, ein Chat oder eine Karte zu sehen ist, hat keine Leiste mehr am unteren Rand.

## Belege
Microsoft beschreibt die Einstellung [1][2] und nennt diesen Wert, aber in anderer Form als die Zahl, die Tunero schreibt. Die Zahl selbst ist nicht dokumentiert. Wir haben den Tweak noch nicht selbst unter Windows getestet, deshalb ist er eine Vorschau. Kein Einfluss auf Framerate oder Latenz. Mit nur einem Bildschirm ändert sich nichts.

## Nachteile & Risiken
Fenster auf den anderen Bildschirmen haben ihre Schaltfläche nur noch in der Taskleiste des Hauptbildschirms.

## Wann du es nicht nutzen solltest
Wenn du auf jedem Bildschirm über dessen Taskleiste zwischen Fenstern wechselst.

## Quellen
1. https://learn.microsoft.com/en-us/windows/apps/develop/settings/settings-common
2. https://support.microsoft.com/en-us/windows/experience/personalization/customize-the-taskbar-in-windows
