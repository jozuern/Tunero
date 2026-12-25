# Registry-Sicherung im Ordner RegBack

## Zusammenfassung
Windows kopiert die Registry bei seiner automatischen Wartung wieder in den Ordner RegBack, wie vor Windows 10 1803. Braucht etwa 100 MB, wirkt sich nicht auf Spiele aus.

## So funktioniert es
Seit Windows 10 Version 1803 sichert Windows die Registry-Strukturen nicht mehr nach \Windows\System32\config\RegBack, die Dateien dort sind 0 KB groß. Wie du das alte Verhalten zurückholst, dokumentiert Microsoft: EnablePeriodicBackup = 1 unter Session Manager\Configuration Manager, danach ein Neustart [1]. Die Kopien macht eine Windows-Aufgabe namens RegIdleBackup [1]. In unserem Test unter Windows 11 reichte der Neustart allein nicht: Die Dateien blieben 0 KB groß, bis diese Aufgabe lief. Windows startet sie von selbst bei der automatischen Wartung, etwa alle 10 Tage. Für eine erste Kopie sofort öffnest du nach dem Neustart das Terminal als Administrator und führst `schtasks /run /i /tn "\Microsoft\Windows\Registry\RegIdleBackup"` aus.

## Warum es helfen kann
Eine Kopie der Registry-Strukturen ist ein weiterer Weg zurück, wenn die Registry beschädigt wird, neben Wiederherstellungspunkten und den Sicherungen von Tunero.

## Belege
Microsoft dokumentiert die Einstellung und die Sicherungsaufgabe [1]. Der Artikel gilt für Windows 10 und nennt den Neustart als Zeitpunkt der Sicherung [1]. Wir haben Windows 11 26H2 in einer virtuellen Maschine getestet: Ohne die Einstellung lief die Aufgabe und ließ die Dateien bei 0 KB, mit ihr füllte dieselbe Aufgabe alle fünf, zusammen etwa 95 MB. Für die Wiederherstellung einer beschädigten Registry empfiehlt Microsoft Wiederherstellungspunkte [1].

## Nachteile & Risiken
Die Kopien brauchen Speicherplatz. Microsoft hat die Sicherung abgeschaltet, um den Platzbedarf von Windows zu verringern [1]. Das Zurückspielen aus RegBack ist ein manueller Schritt in der Windows-Wiederherstellungsumgebung. Rückgängig machen entfernt die Einstellung, schon angelegte Kopien bleiben.

## Wann du es nicht nutzen solltest
Wenn der Speicherplatz knapp ist, oder wenn du ohnehin Wiederherstellungspunkte und Systemabbilder nutzt.

## Quellen
1. https://learn.microsoft.com/en-us/troubleshoot/windows-client/installing-updates-features-roles/system-registry-no-backed-up-regback-folder
