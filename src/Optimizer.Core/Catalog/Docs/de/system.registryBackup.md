# Registry-Sicherung im Ordner RegBack

## Zusammenfassung
Windows kopiert die Registry wieder nach jedem Neustart und nach Zeitplan in den Ordner RegBack, wie vor Windows 10 1803. Kostet etwas Speicherplatz, wirkt sich nicht auf Spiele aus.

## So funktioniert es
Seit Windows 10 Version 1803 sichert Windows die Registry-Strukturen nicht mehr nach \Windows\System32\config\RegBack, die Dateien dort sind 0 KB groß. Wie du das alte Verhalten zurückholst, dokumentiert Microsoft: EnablePeriodicBackup = 1 unter Session Manager\Configuration Manager, danach ein Neustart [1]. Dann sichert Windows die Registry beim Neustart und legt für spätere Sicherungen die Aufgabe RegIdleBackup an [1].

## Warum es helfen kann
Eine Kopie der Registry-Strukturen ist ein weiterer Weg zurück, wenn die Registry beschädigt wird, neben Wiederherstellungspunkten und den Sicherungen von Tunero.

## Belege
Microsoft dokumentiert die Einstellung und die Sicherungsaufgabe [1]. Der Artikel gilt für Windows 10. Dass es unter Windows 11 genauso funktioniert, bestätigt Microsoft nicht, es ist Teil des VM-Testplans von Tunero. Für die Wiederherstellung einer beschädigten Registry empfiehlt Microsoft Wiederherstellungspunkte [1].

## Nachteile & Risiken
Die Kopien brauchen Speicherplatz. Microsoft hat die Sicherung abgeschaltet, um den Platzbedarf von Windows zu verringern [1]. Das Zurückspielen aus RegBack ist ein manueller Schritt in der Windows-Wiederherstellungsumgebung. Rückgängig machen entfernt die Einstellung. Die Aufgabe RegIdleBackup und schon angelegte Kopien bleiben eventuell erhalten.

## Wann du es nicht nutzen solltest
Wenn der Speicherplatz knapp ist, oder wenn du ohnehin Wiederherstellungspunkte und Systemabbilder nutzt.

## Quellen
1. https://learn.microsoft.com/en-us/troubleshoot/windows-client/installing-updates-features-roles/system-registry-no-backed-up-regback-folder
