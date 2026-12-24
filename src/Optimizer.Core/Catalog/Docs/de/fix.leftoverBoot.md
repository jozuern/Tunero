# Startoptionen anderer Tools auf den Windows-Standard zurücksetzen

## Zusammenfassung
Experte, Startkonfiguration: entfernt Startoptionen, die ein anderes Tool oder eine Anleitung gesetzt hat, und stellt den Speicherschutz (DEP) auf den Standard. Braucht einen Neustart.

## So funktioniert es
Startoptionen stehen in der Startkonfiguration, die Windows liest, bevor es startet. Ohne eine Option gilt wieder der Standard von Windows [1]. Nur der Speicherschutz wird geschrieben statt entfernt: Die Option `nx` geht zurück auf OptIn, das die Teile von Windows selbst schützt und die Programme, die darum bitten. Die App exportiert die ganze Startkonfiguration, bevor sie etwas ändert.

## Warum es helfen kann
Ohne die Zeitgeber-Optionen wählt Windows seinen Zeitgeber selbst. Ohne den Testmodus lehnt es Treiber wieder ab, die nur eine Testsignatur tragen, und mit DEP kann Schadcode nicht im geschützten Speicher laufen [1].

## Belege
Microsoft dokumentiert jede dieser Optionen und schreibt über die Zeitgeber-Optionen, dass sie nur zur Fehlersuche genutzt werden sollen [1]. Wir kennen keine Messung, nach der es in Spielen etwas bringt, sie zu setzen oder zu entfernen.

## Nachteile & Risiken
Das ist eine Änderung der Startkonfiguration. Ist BitLocker aktiv, halte deinen Wiederherstellungsschlüssel bereit: Laut Microsoft muss BitLocker vor Änderungen an den Startoptionen eventuell angehalten werden [1]. Ein Treiber, der nur eine Testsignatur hat, lädt ohne den Testmodus nicht mehr, und das Gerät oder Programm dazu geht nicht mehr. Startet der PC nicht richtig, hilft die Systemwiederherstellung nicht, denn sie stellt die Startkonfiguration nicht wieder her. Öffne die Wiederherstellungsumgebung (schalte den PC zweimal hintereinander aus, während Windows startet, dann öffnet sie sich beim nächsten Start [3]; danach Problembehandlung > Erweiterte Optionen > Eingabeaufforderung) und führe `bcdedit /set {default}` mit der Option und ihrem alten Wert aus. Die App behält die exportierte Startkonfiguration in ihrem Datenordner. Mit `bcdedit /import <Datei>` stellst du sie von dort wieder her [2].

## Wann du es nicht nutzen solltest
Wenn du Treiber entwickelst oder ein Programm brauchst, das einen Treiber mit Testsignatur mitbringt. Ändere Startoptionen nur, wenn du direkt am PC sitzt.

## Quellen
1. https://learn.microsoft.com/en-us/windows-hardware/drivers/devtest/bcdedit--set
2. https://learn.microsoft.com/en-us/windows-hardware/manufacture/desktop/bcdedit-command-line-options
3. https://learn.microsoft.com/en-us/windows-hardware/manufacture/desktop/windows-recovery-environment--windows-re--technical-reference
