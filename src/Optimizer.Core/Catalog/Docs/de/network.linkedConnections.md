# Netzlaufwerke in Programmen mit Administratorrechten

## Zusammenfassung
Als Administrator gestartete Programme sehen die Buchstaben deiner Netzlaufwerke. Das hebt eine Trennung auf, die Windows zur Sicherheit macht. Über den Serverpfad geht es auch ohne.

## So funktioniert es
Meldet sich ein Administrator an, legt Windows zwei verknüpfte Sitzungen an: eine eingeschränkte für den Desktop und eine mit vollen Rechten für Programme, die als Administrator laufen [1]. Ein Laufwerksbuchstabe, den du in der einen verbindest, existiert in der anderen nicht [1]. Mit EnableLinkedConnections = 1 trägt Windows den Buchstaben in beide ein [1][2]. Das wirkt nach einem Neustart [1].

## Warum es helfen kann
Ein Programm, das als Administrator läuft, etwa ein Setup, ein Backup-Programm oder Tunero, findet die Dateien auf Z: dann. Meist brauchst du die Einstellung dafür nicht: Gib statt des Buchstabens den Pfad des Servers ein, zum Beispiel \\server\freigabe [3].

## Belege
Microsoft beschreibt den Wert und was er bewirkt [1][2]. Diese Seiten nennen Windows 7 sowie Windows Server 2008 R2 und 2012 R2, nicht Windows 11, und eine dritte Seite nennt den Wert eine nicht unterstützte Methode, die eine Sicherheitsänderung zurücknimmt [3]. Unter Windows 11 haben wir ihn noch nicht geprüft, deshalb ist der Tweak eine Vorschau. Auf Spiele hat er keine Wirkung.

## Nachteile & Risiken
Windows trennt die Sitzungen mit Absicht: Laufwerksbuchstaben gehören aus Sicherheitsgründen zu einer einzigen Sitzung [3]. Mit der Einstellung erreicht jedes Programm, das als Administrator läuft, deine Netzlaufwerke über ihre Buchstaben, auch ein bösartiges. Es gilt auch umgekehrt: Ein Programm ohne Administratorrechte kann einen Laufwerksbuchstaben verbinden, und Programme mit Administratorrechten sehen ihn dann. Die Einstellung hilft nicht, wenn Windows vor dem Start eines Programms als Administrator ein Passwort verlangt, denn dann nutzt es eine weitere Sitzung [1].

## Wann du es nicht nutzen solltest
Immer wenn der Pfad des Servers genügt, auf einem Firmen-PC und mit einem Konto, das kein Administrator ist: Nur Administratoren haben die zwei verknüpften Sitzungen [3].

## Quellen
1. https://learn.microsoft.com/en-us/troubleshoot/windows-client/networking/mapped-drives-not-available-from-elevated-command
2. https://learn.microsoft.com/en-us/previous-versions/windows/it-pro/windows-server-2008-r2-and-2008/ee844140(v=ws.10)
3. https://learn.microsoft.com/en-us/troubleshoot/windows-server/windows-security/cannot-copy-files-from-mapped-drive-to-local-directory
