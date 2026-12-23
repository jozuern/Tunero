# Änderungen erneut anwenden, wenn Windows sie zurücksetzt

## Zusammenfassung
Zwei Minuten nach deiner Anmeldung startet Tunero kurz von selbst, wendet deine Änderungen erneut an, die ein Windows-Update zurückgesetzt hat, und beendet sich.

## So funktioniert es
Beim Einschalten legt Tunero für dein Konto eine geplante Aufgabe im Ordner Tunero der Aufgabenplanung an. Schaltet ein anderer Administrator sie ein, bekommt er eine eigene. Sie startet bei deiner Anmeldung mit zwei Minuten Verzögerung [1][2], läuft unter deinem Konto mit Administratorrechten („mit höchsten Privilegien ausführen“) [3] und braucht deshalb keine Bestätigung. Dabei startet sie Tunero mit `--reapply`. Tunero prüft den PC dann wie die Übersicht und sucht die Änderungen, die dort als zurückgesetzt stehen und für die „Erneut anwenden“ angeboten wird. Davon wendet es die an, die seit einem Windows-Update zurückgesetzt sind (die Windows-Version hat sich geändert, seit du sie angewendet hast oder Tunero sie zuletzt unverändert vorgefunden hat), und beendet sich danach. Eine Änderung, die du selbst in Windows zurückgestellt hast, bleibt so, wie du sie gelassen hast. Dasselbe gilt für eine Einstellung, die zwei deiner Änderungen unterschiedlich setzen (etwa ein Tweak und die Seite Dienste & Aufgaben beim selben Dienst). Die Übersicht zeigt sie dir, und du entscheidest. Wurde Windows auf eine frühere Version zurückgesetzt (Systemwiederherstellung, ein deinstalliertes Update), lässt die Aufgabe die Änderungen in Ruhe, die dabei verloren gingen, auch nach dem nächsten Update. Vorschau-Tweaks, Expertenänderungen, startkritische Änderungen und alles, was Anti-Cheats betreffen kann, wendet die Aufgabe nie an. Die Übersicht nennt sie dir, und sie bleiben auf der Seite Änderungen für deine Entscheidung. Öffnest du Tunero das nächste Mal, sagt die Übersicht einmal, was erneut angewendet wurde. Sonst ändert sich nichts, und kein Tunero-Prozess läuft weiter. Die Aufgabe ist eine Änderung wie jede andere: Die Seite Änderungen führt sie, und Rückgängig entfernt sie.

Einrichten lässt sich die Aufgabe nur, wenn Tunero in einem Ordner liegt, den nur Administratoren ändern können (Programme oder eine Installation von winget oder Chocolatey für alle Benutzer). Die Aufgabe startet die Datei nämlich ohne Nachfrage mit Administratorrechten, und eine Datei im Download-Ordner könnte jedes Programm austauschen, das du startest.

## Warum es helfen kann
Ein Windows-Update kann Werte auf Windows-Standards zurücksetzen. Ohne die Aufgabe zeigt dir die Übersicht das erst beim nächsten Öffnen von Tunero als zurückgesetzt. Mit ihr sind die Werte ohne dein Zutun wieder da. Nach einer Reparatur, bei der die Windows-Version gleich bleibt, wendet die Aufgabe nichts an, und die Übersicht zeigt die Änderungen als zurückgesetzt.

## Belege
Keine eigene Wirkung auf die Leistung: Sie erhält nur die Wirkung der Änderungen, die du schon gewählt hast. Der Lauf dauert nach der Anmeldung einige Sekunden, etwa so lange wie eine Prüfung.

## Nachteile & Risiken
Auch eine Änderung, die Windows absichtlich zurückgesetzt hat (ein neuer Standard, der ein Problem behebt, oder eine Einstellung, die eine Richtlinie des Administrators steuert), kommt zurück. Jeder Lauf, der etwas anwendet, fügt dem Änderungsprotokoll eine Zeile hinzu und legt bei eingeschaltetem Computerschutz einen Wiederherstellungspunkt an. Verschiebst oder löschst du die Datei, schlägt die Aufgabe fehl, bis du sie vom neuen Ort aus aus- und wieder einschaltest. Deinstallierst du Tunero über seine eigenen Einstellungen (Einstellungen > Deinstallieren), wird die Aufgabe entfernt.

## Wann du es nicht nutzen solltest
Wenn du erst sehen willst, was ein Update zurückgesetzt hat, bevor etwas erneut angewendet wird. Nutze dann „Erneut anwenden“ auf der Übersicht. Auch auf einem PC, den andere verwalten, solltest du die Aufgabe nicht einschalten.

## Quellen
1. https://learn.microsoft.com/en-us/windows/win32/taskschd/logon-trigger-example--xml-
2. https://learn.microsoft.com/en-us/windows/win32/taskschd/taskschedulerschema-delay-logontriggertype-element
3. https://learn.microsoft.com/en-us/windows/win32/taskschd/principal-runlevel
