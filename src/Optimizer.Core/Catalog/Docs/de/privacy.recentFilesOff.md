# Keine zuletzt geöffneten Dateien in Start, Sprunglisten und Explorer

## Zusammenfassung
Schaltet „Empfohlene Dateien im Startmenü, zuletzt verwendete Dateien im Datei-Explorer und Elemente in Sprunglisten anzeigen“ aus. Dort erscheinen dann keine zuletzt geöffneten Dateien mehr.

## So funktioniert es
Laut Microsoft schaltet der Registry-Wert Start_TrackDocs = 0 unter HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced die empfohlenen Dateien in Start ab. Er gehört zum Schalter „Empfohlene Dateien im Startmenü, zuletzt verwendete Dateien im Datei-Explorer und Elemente in Sprunglisten anzeigen“ unter Einstellungen > Personalisierung > Start. Microsofts Seite nennt ihn noch mit seinem älteren Namen, englisch "Show recently opened items in Start, Jump Lists, and File Explorer" [1].

## Warum es helfen kann
Wer mit auf deinen Bildschirm schaut, sieht nicht, welche Dateien du zuletzt geöffnet hast.

## Belege
Microsoft beschreibt die Einstellung [1]. Die Liste liegt auf diesem PC, es geht also darum, was andere sehen. Sie ist eine Datenschutzeinstellung und ändert weder Framerate noch Latenz.

## Nachteile & Risiken
Du kommst nicht mehr schnell an zuletzt geöffnete Dateien in Start, in den Sprunglisten der Taskleiste und auf der Startseite des Explorers.

## Wann du es nicht nutzen solltest
Wenn du Dateien über die Listen der zuletzt geöffneten Elemente wieder öffnest.

## Quellen
1. https://learn.microsoft.com/en-us/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services
