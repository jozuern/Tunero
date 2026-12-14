# Autostart-Eintrag löschen

## Zusammenfassung
Löscht diesen Autostart-Eintrag (Registry-Wert oder Schlüssel, Datei im Autostart-Ordner, Aufgabe eines Programms) wie Autoruns. Tunero sichert ihn vorher, die Seite Änderungen stellt ihn wieder her.

## So funktioniert es
Windows führt die Befehlszeilen in den Run-Schlüsseln bei jeder Anmeldung aus, die in den RunOnce-Schlüsseln einmal [1]. Ein Run-Schlüssel aus einer Gruppenrichtlinie [5] und der Wert AutoRun des Command Processor, den cmd.exe bei jedem Start ausführt [4], funktionieren genauso, ebenso die Dateien in den Autostart-Ordnern und die geplanten Aufgaben, die andere Programme anlegen [2]. Ausschalten behält den Eintrag und markiert ihn als deaktiviert; Löschen entfernt ihn, so wie Autoruns [2]. Vorher speichert Tunero, was es löscht: einen Registry-Wert mit seinem Typ, eine Datei im Autostart-Ordner mit ihrem Inhalt, eine Aufgabe als das XML, das die Aufgabenplanung exportiert. Rückgängig schreibt den Wert oder die Datei zurück oder legt die Aufgabe aus ihrem XML unter demselben Namen und Konto wieder an [3]. Eine Aufgabe mit gespeichertem Kennwort wird nicht angeboten, weil sie sich nur mit diesem Kennwort wieder anlegen ließe [3].

Eine Überwachung beim Programmende ist ein ganzer Schlüssel statt eines einzelnen Werts: ein Schlüssel mit dem Namen eines Programms unter SilentProcessExit, dessen Wert MonitorProcess eine Befehlszeile enthält, die Windows starten kann, wenn sich dieses Programm selbst beendet oder von einem anderen Prozess beendet wird [6]. Löschen entfernt diesen Schlüssel, und Tunero speichert ihn vorher mit allen Werten und Unterschlüsseln; Rückgängig legt den Schlüssel wieder an und schreibt sie zurück. Die Berechtigungen des Schlüssels werden nicht gespeichert: Der wiederhergestellte Schlüssel bekommt die des Schlüssels darüber. Eingeschaltet wird die Überwachung durch ein Flag im Schlüssel Image File Execution Options des Programms [6]; Löschen lässt dieses Flag stehen, die Befehlszeile und der Berichtsmodus, der sie startet [6], verschwinden mit dem Schlüssel.

## Warum es helfen kann
Ein Eintrag, dessen Programm deinstalliert wurde, bleibt in der Liste und zeigt auf eine Datei, die es nicht mehr gibt; Löschen räumt die Liste auf. RunOnce-, Richtlinien-Run- und AutoRun-Einträge lassen sich auf dieser Seite nicht ausschalten, Löschen ist hier also der einzige Weg, sie zu stoppen. Das gilt auch für eine Überwachung beim Programmende, und eine, die du nicht selbst zum Debuggen eingerichtet hast, solltest du entfernen: MITRE ATT&CK beschreibt sie auf der Seite zu Image File Execution Options Injection, einer Technik, mit der Angreifer ihr eigenes Programm starten lassen [7].

## Belege
Nichts Messbares: Ein Eintrag, der auf eine fehlende Datei zeigt, kostet bei der Anmeldung fast nichts. Bei Einträgen, die noch ein Programm starten, ist der Effekt derselbe wie beim Ausschalten.

## Nachteile & Risiken
Das Programm startet nicht mehr von selbst und legt den Eintrag oder die Aufgabe beim nächsten Start oder Update vielleicht wieder an. Ein RunOnce-Eintrag, den ein Installer für die nächste Anmeldung hinterlassen hat (um ein Update abzuschließen), läuft nicht; stelle ihn auf der Seite Änderungen wieder her, wenn das Programm danach Probleme macht. Fehlt die Update-Aufgabe eines Programms, aktualisiert es sich nicht mehr selbst. Eine gelöschte Überwachung beim Programmende beendet eine Debugging-Einrichtung: kein Speicherabbild und keine Benachrichtigung mehr, wenn das Programm endet [6], bis du den Schlüssel wiederherstellst.

## Wann du es nicht nutzen solltest
Bei Einträgen, die du nur pausieren willst: Schalte sie stattdessen aus, dann bleiben sie in der Liste. Bei RunOnce-Einträgen eines Installers, den du gerade ausgeführt hast: Lass ihn zuerst mit einem Neustart fertig werden. Bei der Update-Aufgabe eines Programms, das du behältst: Schalte sie lieber aus oder lass sie, statt sie zu löschen. Bei einer Überwachung beim Programmende, die du mit GFlags eingerichtet hast, um herauszufinden, warum sich ein Programm schließt: Behalte sie, bis du fertig bist.

## Quellen
1. https://learn.microsoft.com/en-us/windows/win32/setupapi/run-and-runonce-registry-keys
2. https://learn.microsoft.com/en-us/sysinternals/downloads/autoruns
3. https://learn.microsoft.com/en-us/windows/win32/taskschd/taskfolder-registertask
4. https://learn.microsoft.com/en-us/windows-server/administration/windows-commands/cmd
5. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-admx-logon
6. https://learn.microsoft.com/en-us/windows-hardware/drivers/debugger/registry-entries-for-silent-process-exit
7. https://attack.mitre.org/techniques/T1546/012/
