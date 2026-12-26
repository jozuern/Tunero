# Erzwungene Plattformuhr entfernen (useplatformclock)

## Zusammenfassung
Riskant, Startkonfiguration: entfernt useplatformclock, eine Debug-Option aus älteren Anleitungen. Sie erzwingt einen langsameren Zeitgeber. Ohne sie wählt Windows den Zeitgeber wieder selbst.

## So funktioniert es
Die Startoption useplatformclock zwingt Windows, die Plattformuhr als Leistungszähler zu nutzen. Laut Microsoft ist sie nur zur Fehlersuche gedacht [1]. Die Plattformuhr ist der HPET oder der ACPI-PM-Timer. Normalerweise nutzt Windows den Zeitstempelzähler der CPU (TSC), wenn er geeignet ist [2]. Die App löscht die Option, nachdem sie die Startkonfiguration exportiert hat.

## Warum es helfen kann
Den TSC auszulesen dauert einige Dutzend bis einige Hundert CPU-Takte. Ein Zeitgeber der Plattform braucht etwa 0,8 bis 1,0 Mikrosekunden und einen Systemaufruf [2].

## Belege
Den Kostenunterschied dokumentiert Microsoft [2]. Wie stark er sich auf die FPS auswirkt, hängt davon ab, wie oft ein Spiel die Zeit abfragt.

## Nachteile & Risiken
Das ist eine Änderung der Startkonfiguration. Ist BitLocker aktiv, halte deinen Wiederherstellungsschlüssel bereit: Laut Microsoft muss BitLocker vor Änderungen an den Startoptionen eventuell angehalten werden [1]. Startet der PC nicht richtig, hilft die Systemwiederherstellung nicht, denn sie stellt die Startkonfiguration nicht wieder her. Öffne die Wiederherstellungsumgebung (schalte den PC zweimal hintereinander aus, während Windows startet, dann öffnet sie sich beim nächsten Start [4]; danach Problembehandlung > Erweiterte Optionen > Eingabeaufforderung) und führe `bcdedit /set {default} useplatformclock yes` aus, um die Einstellung zurückzusetzen [1][3]. Die App exportiert vor der Änderung außerdem die komplette Startkonfiguration in den Ordner ProgramData\Tunero\exports des Windows-Laufwerks (in der Wiederherstellungsumgebung kann es einen anderen Buchstaben haben). Mit `bcdedit /import <Datei>` stellst du sie von dort wieder her [3].

## Wann du es nicht nutzen solltest
Nichts zu tun, wenn die Option nicht gesetzt ist. Ändere Startoptionen nur, wenn du direkt am PC sitzt.

## Quellen
1. https://learn.microsoft.com/en-us/windows-hardware/drivers/devtest/bcdedit--set
2. https://learn.microsoft.com/en-us/windows/win32/sysinfo/acquiring-high-resolution-time-stamps
3. https://learn.microsoft.com/en-us/windows-hardware/manufacture/desktop/bcdedit-command-line-options
4. https://learn.microsoft.com/en-us/windows-hardware/manufacture/desktop/windows-recovery-environment--windows-re--technical-reference
