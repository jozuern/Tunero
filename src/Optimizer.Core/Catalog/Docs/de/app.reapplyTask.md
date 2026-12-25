# Änderungen erneut anwenden, wenn Windows sie zurücksetzt

## Zusammenfassung
Zwei Minuten nach deiner Anmeldung startet Tunero kurz von selbst, wendet deine Änderungen erneut an, die ein Windows-Update zurückgesetzt hat, und beendet sich.

## So funktioniert es
Beim Einschalten legt Tunero für dein Konto eine geplante Aufgabe im Ordner Tunero der Aufgabenplanung an. Schaltet ein anderer Administrator sie ein, bekommt er eine eigene. Sie startet bei deiner Anmeldung mit zwei Minuten Verzögerung [1][2]. Windows führt sie als SYSTEM aus [3], deshalb braucht sie keine Bestätigung. Dabei startet sie Tunero mit `--reapply` und der ID deines Kontos. Tunero prüft den PC dann wie die Übersicht und sucht die Änderungen, die nicht mehr aktiv sind. Davon wendet es die an, die seit einem Windows-Update zurückgesetzt sind (die Windows-Version hat sich geändert, seit du sie angewendet hast oder Tunero sie zuletzt unverändert vorgefunden hat), und beendet sich danach. Eine Änderung, die du selbst in Windows zurückgestellt hast, bleibt so, wie du sie gelassen hast. Dasselbe gilt für eine Einstellung, die zwei deiner Änderungen unterschiedlich setzen (etwa ein Tweak und die Seite Dienste & Aufgaben beim selben Dienst). Die Übersicht zeigt sie dir, und du entscheidest. Hast du dich bei einer Änderung schon für „So lassen“ entschieden, bleibt es dabei. Wurde Windows auf eine frühere Version zurückgesetzt (Systemwiederherstellung, ein deinstalliertes Update), lässt die Aufgabe die Änderungen in Ruhe, die dabei verloren gingen, auch nach dem nächsten Update. Vorschau-Tweaks, Expertenänderungen, startkritische Änderungen und alles, was Anti-Cheats betreffen kann, wendet die Aufgabe nie an. Die Übersicht nennt sie dir, und sie bleiben auf der Seite Änderungen für deine Entscheidung. Öffnest du Tunero das nächste Mal, sagt die Übersicht einmal, was erneut angewendet wurde. Sonst ändert sich nichts, und kein Tunero-Prozess läuft weiter. Die Aufgabe ist eine Änderung wie jede andere: Die Seite Änderungen führt sie, und Rückgängig entfernt sie.

Die Aufgabe läuft als SYSTEM und nicht unter deinem Konto, weil ein .NET-Programm vor seinem Start Einstellungen aus Umgebungsvariablen liest, und eine davon lädt eine DLL in das Programm [4]. Jedes Programm, das du startest, kann Variablen für dein Konto setzen. Beim Fenster steht die Nachfrage von Windows dazwischen, bei der Aufgabe nicht. SYSTEM bekommt die Variablen deines Kontos nicht. Bis Version 1.8 lief die Aufgabe unter deinem Konto. Tunero ersetzt eine solche Aufgabe, wenn es das nächste Mal startet.

Einrichten lässt sich die Aufgabe nur, wenn Tunero in einem Ordner liegt, den nur Administratoren ändern können (Programme oder eine Installation von winget oder Chocolatey für alle Benutzer). Die Aufgabe startet die Datei nämlich ohne Nachfrage mit Systemrechten, und eine Datei im Download-Ordner könnte jedes Programm austauschen, das du startest.

## Warum es helfen kann
Ein Windows-Update kann Werte auf Windows-Standards zurücksetzen. Ohne die Aufgabe zeigt dir die Übersicht das erst, wenn du Tunero das nächste Mal öffnest. Mit ihr sind die Werte ohne dein Zutun wieder da. Nach einer Reparatur, bei der die Windows-Version gleich bleibt, wendet die Aufgabe nichts an, und die Übersicht nennt dir die Änderungen.

## Belege
Keine eigene Wirkung auf die Leistung: Sie erhält nur die Wirkung der Änderungen, die du schon gewählt hast. Der Lauf dauert nach der Anmeldung einige Sekunden, etwa so lange wie ein Scan.

## Nachteile & Risiken
Tunero läuft bei jeder Anmeldung für ein paar Sekunden mit den höchsten Rechten und ohne Nachfrage. Dabei liest es wie bei jedem Scan die Registry und Dateien deines Kontos. Ein unentdeckter Fehler dabei würde hier schwerer wiegen als in einem Fenster, das du selbst geöffnet hast. SYSTEM gehört nicht zu deiner Anmeldung [5]: Die Tastenkürzel der Bedienungshilfen, die Verzögerungen von Menüs und beim Zeigen mit der Maus und die Refresh-Rate eines Monitors bleiben für dich auf der Übersicht stehen, und manche Einstellungen deines Kontos wirken erst ab der nächsten Anmeldung.

Auch eine Änderung, die Windows absichtlich zurückgesetzt hat (ein neuer Standard, der ein Problem behebt, oder eine Einstellung, die eine Richtlinie des Administrators steuert), kommt zurück. Jeder Lauf, der etwas anwendet, fügt dem Änderungsprotokoll eine Zeile hinzu und legt bei eingeschaltetem Computerschutz einen Wiederherstellungspunkt an. Verschiebst oder löschst du die Datei, schlägt die Aufgabe fehl, bis du sie vom neuen Ort aus aus- und wieder einschaltest. Deinstallierst du Tunero über seine eigenen Einstellungen (Einstellungen > Deinstallieren), wird die Aufgabe entfernt.

## Wann du es nicht nutzen solltest
Wenn du erst sehen willst, was ein Update zurückgesetzt hat, bevor etwas erneut angewendet wird. Die Übersicht nennt dir dann jede Änderung, und du wählst dort aus. Auch auf einem PC, den andere verwalten, solltest du die Aufgabe nicht einschalten.

## Quellen
1. https://learn.microsoft.com/en-us/windows/win32/taskschd/logon-trigger-example--xml-
2. https://learn.microsoft.com/en-us/windows/win32/taskschd/taskschedulerschema-delay-logontriggertype-element
3. https://learn.microsoft.com/en-us/windows/win32/taskschd/security-contexts-for-running-tasks
4. https://learn.microsoft.com/en-us/dotnet/core/runtime-config/debugging-profiling
5. https://learn.microsoft.com/en-us/windows/win32/services/localsystem-account
