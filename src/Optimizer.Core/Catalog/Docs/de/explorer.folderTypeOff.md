# Explorer: keine automatischen Ordnertypen

## Zusammenfassung
Der Explorer prüft nicht mehr, was in einem Ordner liegt, um eine Ansicht für Bilder, Musik oder Videos zu wählen. Große Ordner können schneller aufgehen.

## So funktioniert es
Der Explorer sieht sich den Inhalt eines Ordners an und gibt ihm eine Vorlage, zum Beispiel für Bilder oder Musik. Tunero setzt FolderType = NotSpecified unter Bags\AllFolders\Shell, damit bekommt jeder Ordner die allgemeine Vorlage [1][2]. Der Wert ist von Microsoft nicht dokumentiert. Ordner, deren Ansicht du selbst geändert hast, können sie behalten.

## Warum es helfen kann
In Ordnern mit Hunderten oder Tausenden Dateien, etwa in den Downloads, kann die Prüfung die Liste verzögern [1][2].

## Belege
Zwei Anleitungen, die zweite weitgehend nach der ersten, beschreiben den Wert und seine Wirkung [1][2], beide ohne gemessene Zeit. In unserem Test unter Windows 11 26H2 öffnete sich ein neuer Ordner mit Bildern als einfache Liste statt mit großen Symbolen. Wie schnell große Ordner aufgehen, haben wir nicht gemessen. Keine Wirkung auf Spiele.

## Nachteile & Risiken
Ordner voller Bilder oder Videos zeigen nicht mehr von selbst große Vorschaubilder. Die Ansicht wählst du im Explorer über Anzeigen.

## Wann du es nicht nutzen solltest
Wenn dir gefällt, dass Bilder- und Musikordner eine eigene Ansicht bekommen, oder wenn deine Ordner ohnehin schnell aufgehen.

## Quellen
1. https://www.windowslatest.com/2024/03/04/windows-11-can-open-big-folders-in-file-explorer-faster-if-you-turn-off-folder-discovery/
2. https://www.wisecleaner.com/think-tank/821-How-to-Disable-or-Enable-Folder-Type-Discovery-in-Windows-11.html
