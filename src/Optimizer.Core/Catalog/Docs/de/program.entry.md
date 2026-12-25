# Programm ohne funktionierendes Deinstallationsprogramm entfernen

## Zusammenfassung
Nimmt dieses Programm aus der Liste der installierten Programme, weil sein eigenes Deinstallationsprogramm fehlt oder defekt ist. Danach sucht Tunero, was von ihm übrig ist.

## So funktioniert es
Installer tragen jedes Programm als eigenen Schlüssel unter dem Schlüssel Uninstall der Registry ein, mit Name, Ordner und dem Befehl, der es entfernt. Microsoft beschreibt diese Werte für Programme aus dem Windows Installer [1], andere Installer nutzen dieselbe Stelle. Diese Liste zeigen die Einstellungen und Tunero. Ist die Datei aus dem Befehl weg oder stürzt sie ab, lässt sich das Programm auf dem normalen Weg nicht mehr deinstallieren und bleibt in der Liste stehen.

Tunero löscht dann diesen einen Schlüssel und sichert ihn vorher mit allen Werten. Rückgängig auf der Seite Änderungen schreibt ihn zurück. Die Dateien bleiben bei diesem Schritt unberührt: Danach zeigt Tunero den Ordner und die Verknüpfungen des Programms unter **Zurückgeblieben**, und was du dort anhakst, kommt in den Papierkorb.

## Warum es helfen kann
Das Programm verschwindet aus der Liste, und sein Ordner lässt sich entfernen: Solange der Eintrag da ist, gilt der Ordner für Tunero als benutzt und wird nicht angeboten.

## Belege
Nichts Messbares. Der Eintrag selbst kostet weder Zeit noch Arbeitsspeicher. Was du zurückbekommst, ist der Platz des Ordners.

## Nachteile & Risiken
Nur das eigene Deinstallationsprogramm kennt alles, was das Programm eingerichtet hat. Einstellungen in der Registry, Dienste, Treiber und Dateien in anderen Ordnern können zurückbleiben. Funktioniert das Programm noch, dann auch weiterhin, aber Windows führt es nicht mehr auf, und manche Programme finden für Updates ihre eigene Installation nicht mehr.

## Wann du es nicht nutzen solltest
Wenn du den Installer noch hast: Installiere das Programm noch einmal über das alte und deinstalliere es dann normal. Das entfernt mehr. Programme, die mit dem Windows Installer kamen, bietet Tunero hier nicht an, weil Windows über sie weitere Einträge führt. Für sie beschreibt Microsoft eine Problembehandlung, und zwar im Teil für Windows 10 [2].

## Quellen
1. https://learn.microsoft.com/en-us/windows/win32/msi/uninstall-registry-key
2. https://support.microsoft.com/de-de/windows/deployment/install-upgrade/fix-problems-that-block-programs-from-being-installed-or-removed
