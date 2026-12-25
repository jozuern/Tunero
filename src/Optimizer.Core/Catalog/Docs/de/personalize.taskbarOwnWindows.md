# Taskleiste: nur Fenster des eigenen Bildschirms

## Zusammenfassung
Hat jeder Bildschirm eine Taskleiste, zeigt jede nur die Fenster, die auf diesem Bildschirm offen sind.

## So funktioniert es
Zeigt Windows auf allen Bildschirmen eine Taskleiste [2], gibt es für die Schaltflächen offener Fenster drei Möglichkeiten: auf jeder Taskleiste, auf der Haupttaskleiste und der Taskleiste des Bildschirms mit dem Fenster, oder nur auf der Taskleiste dieses Bildschirms [1]. Tunero setzt MMTaskbarMode = 2, die letzte davon [1]. Ändern sich die Schaltflächen nicht sofort, melde dich ab und wieder an.

## Warum es helfen kann
Jede Taskleiste ist kürzer und zeigt das, was du auf diesem Bildschirm siehst.

## Belege
Microsoft nennt diesen Wert [1], aber in anderer Form als die Zahl, die Tunero schreibt. Die Zahl selbst ist nicht dokumentiert. Wir haben den Tweak noch nicht selbst unter Windows getestet, deshalb ist er eine Vorschau. Kein Einfluss auf Framerate oder Latenz. Einen Unterschied siehst du nur mit mindestens zwei Bildschirmen und einer Taskleiste auf jedem.

## Nachteile & Risiken
Um zu einem Fenster zu wechseln, musst du wissen, auf welchem Bildschirm es offen ist.

## Wann du es nicht nutzen solltest
Wenn du jedes Fenster über die Haupttaskleiste erreichen willst.

## Quellen
1. https://learn.microsoft.com/en-us/windows/apps/develop/settings/settings-common
2. https://support.microsoft.com/en-us/windows/experience/personalization/customize-the-taskbar-in-windows
