# Taskleiste: Schaltflächen nie gruppieren

## Zusammenfassung
Zeigt jedes Fenster als eigene Schaltfläche mit Beschriftung in der Taskleiste, auf dem Hauptbildschirm und auf weiteren Bildschirmen.

## So funktioniert es
„Taskleistenschaltflächen kombinieren und Beschriftungen ausblenden“ kennt die Stufen immer (Standard), wenn die Taskleiste voll ist, und nie, mit eigener Auswahl für weitere Bildschirme [1]. Tunero setzt TaskbarGlomLevel und MMTaskbarGlomLevel auf 2 (nie). Microsoft beschreibt die Einstellung [1], dokumentiert die Registry-Werte dahinter aber nicht. Tunero schreibt dieselben Werte, die Windows für die Einstellung speichert. Wir haben das auf einer echten Windows-11-Installation (26H2) geprüft: Die Änderung wirkt, und Rückgängig machen stellt den alten Zustand wieder her. Die Schaltflächen ändern sich, nachdem du dich ab- und wieder angemeldet hast.

## Warum es helfen kann
Du wechselst mit einem Klick ins richtige Fenster, statt es erst aus einer Gruppe auszuwählen.

## Belege
Reine Geschmackssache, ohne Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
Bei vielen Fenstern werden die Schaltflächen klein, und die Taskleiste fängt an zu scrollen [1].

## Wann du es nicht nutzen solltest
Wenn du oft viele Fenster offen hast.

## Quellen
1. https://support.microsoft.com/en-us/windows/experience/personalization/customize-the-taskbar-in-windows
