# Windows-Funktion hinzufügen oder entfernen

## Zusammenfassung
Fügt diese optionale Windows-Funktion (Feature on Demand) mit DISM hinzu oder entfernt sie, wie unter Einstellungen > System > Optionale Features. Beim Hinzufügen lädt Windows sie über Windows Update.

## So funktioniert es
Optionale Funktionen sind Teile von Windows, die getrennt installiert werden, etwa PowerShell ISE oder der OpenSSH-Client [1]. Tunero führt DISM mit /Remove-Capability oder /Add-Capability aus. Beim Hinzufügen holt DISM das Paket über Windows Update [2]. Rückgängig fügt die Funktion wieder hinzu oder entfernt sie wieder.

## Warum es helfen kann
Wenn du Tools entfernst, die du nicht nutzt, gibt das ein paar Megabyte frei, und sie verschwinden aus dem Start-Menü und der Befehlszeile. Eine Funktion wieder hinzuzufügen (etwa WMIC für ein altes Skript) geht ohne Installer aus fremder Quelle.

## Belege
Von Microsoft beschrieben [1][2]. Optionale Funktionen laufen nicht im Hintergrund, Entfernen ändert also weder Framerate noch Latenz.

## Nachteile & Risiken
Programme oder Skripte, die ein entferntes Tool aufrufen, funktionieren nicht mehr, bis du es wieder hinzufügst. Zum Hinzufügen braucht Windows Update eine Internetverbindung.

## Wann du es nicht nutzen solltest
Wenn du das Tool nutzt oder ein altes Skript oder Installer es aufruft.

## Quellen
1. https://learn.microsoft.com/en-us/windows-hardware/manufacture/desktop/features-on-demand-non-language-fod
2. https://learn.microsoft.com/en-us/windows-hardware/manufacture/desktop/dism-capabilities-package-servicing-command-line-options
