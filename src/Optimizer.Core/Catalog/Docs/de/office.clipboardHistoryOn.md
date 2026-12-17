# Zwischenablageverlauf an

## Zusammenfassung
Schaltet den Zwischenablageverlauf ein: Mit Windows + V siehst du, was du zuvor kopiert hast, und kannst jeden Eintrag noch einmal einfügen.

## So funktioniert es
Tunero setzt EnableClipboardHistory auf 1, den Benutzerwert hinter Einstellungen > System > Zwischenablage > Zwischenablageverlauf [1]. Microsoft beschreibt den Schalter [1], der Registry-Wert dahinter ist aber nicht dokumentiert. Tunero schreibt denselben Wert, den Windows beim Umlegen des Schalters speichert. Solange kein Test auf einer echten Windows-Installation die Wirkung bestätigt, trägt die Option das Etikett „Vorschau“.

## Warum es helfen kann
Wer mehrere Dinge zwischen Dokumenten kopiert, muss nicht mehr ständig das Fenster wechseln. Angeheftete Einträge bleiben für Texte da, die du oft einfügst.

## Belege
Eine Standardfunktion von Windows [1]. Du gewinnst Komfort, keine Geschwindigkeit.

## Nachteile & Risiken
Der Verlauf behält alles, was du kopierst, auch Passwörter aus Texten. Nicht angeheftete Einträge löscht Windows beim Neustart. Die Synchronisierung auf andere Geräte ist eine eigene Einstellung, die Tunero nicht ändert. Lässt sich nicht mit „Zwischenablageverlauf aus“ kombinieren, das den Verlauf per Richtlinie sperrt [2].

## Wann du es nicht nutzen solltest
Auf einem PC, den du mit anderen teilst, oder wenn du oft vertrauliche Daten kopierst und sie nicht in einer Liste aufbewahren willst.

## Quellen
1. https://support.microsoft.com/en-us/windows/clipboard-in-windows-c436501e-985d-1c8d-97ea-fe46ddf338c6
2. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-experience
