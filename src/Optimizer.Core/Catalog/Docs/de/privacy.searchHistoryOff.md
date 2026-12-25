# Suche: kein Verlauf auf diesem Gerät

## Zusammenfassung
Die Windows-Suche speichert deine Suchen nicht mehr auf diesem PC, wie der Schalter „Suchverlauf auf diesem Gerät“. Vorhandener Verlauf bleibt.

## So funktioniert es
Die Windows-Suche speichert deinen Suchverlauf auf dem Gerät, damit sie schneller findet, was du suchst. Eine App, nach der du schon gesucht hast, steht dann zum Beispiel weiter oben [1]. Der Schalter liegt in den Einstellungen unter Datenschutz und Sicherheit auf der Seite zur Suche, die früher „Suchberechtigungen“ hieß [1]. Tunero setzt IsDeviceSearchHistoryEnabled auf 0. Microsoft dokumentiert den Registry-Wert hinter dem Schalter nicht. Die Anleitung [2] zeigt den Wert, den der Schalter schreibt. Wir haben das auf einer echten Windows-11-Installation (26H2) geprüft: Die Änderung wirkt, und Rückgängig machen stellt den alten Zustand wieder her.

## Warum es helfen kann
Andere, die dieses Konto nutzen, sehen nicht, wonach du gesucht hast.

## Belege
Eine Frage der persönlichen Vorliebe, ohne Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
Die Suche sortiert Ergebnisse nicht mehr nach früheren Suchen. Gespeicherter Verlauf bleibt, bis du „Suchverlauf auf dem Gerät löschen“ wählst [1].

## Wann du es nicht nutzen solltest
Wenn die Suche sich merken soll, was du oft öffnest.

## Quellen
1. https://support.microsoft.com/en-us/windows/privacy/windows-search-and-privacy
2. https://www.elevenforum.com/t/enable-or-disable-recent-search-history-in-windows-11.5395/
