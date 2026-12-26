# Geplante Aufgabe

## Zusammenfassung
Schaltet diese geplante Aufgabe ein oder aus. Viele Updater und Launcher nutzen solche Aufgaben statt eines Autostart-Eintrags.

## So funktioniert es
Tunero aktiviert oder deaktiviert die Aufgabe in der Aufgabenplanung [1]. Auslöser und Aktionen bleiben unverändert. Danach liest Tunero die Aufgabe noch einmal: Nimmt Windows die Änderung nicht an, schlägt sie mit einer Meldung fehl, statt erledigt auszusehen. Rückgängig machen stellt den vorherigen Zustand wieder her.

## Warum es helfen kann
Eine Aufgabe, die bei der Anmeldung ein Programm startet, kann die Anmeldung verlangsamen. Eine, die nach Zeitplan läuft, belegt RAM und CPU-Zeit, solange sie läuft.

## Belege
Schneller werden kann die Anmeldung nur, wenn die Aufgabe dabei läuft; der Effekt auf die Framerate hängt davon ab, was das Programm im Hintergrund tut. Viele Windows-eigene Aufgaben laufen nur, wenn der PC nichts zu tun hat und am Strom hängt [2]. Sie auszuschalten bringt in einem Spiel nichts.

## Nachteile & Risiken
Updater, die die Aufgabe nutzen, suchen nicht mehr selbst nach Updates; aktualisiere das Programm ab und zu von Hand.

Windows-eigene Aufgaben lassen sich nur mit „Riskante Änderungen erlauben“ in den Einstellungen ausschalten, und was sie tun, passiert dann nicht mehr. Aufgaben für Updates, den Schutz des PCs, Reparaturen, die Uhr, Laufwerke, Geräte, Anmeldung und Netzwerk bleiben an: Tunero schaltet sie nicht um. Ein paar andere gehören allein dem System, und Windows lehnt die Änderung auch für Administratoren ab [3].

## Wann du es nicht nutzen solltest
Bei Aufgaben von Sicherheitssoftware und Treibern und bei einer Windows-Aufgabe, deren Zweck du nicht kennst.

## Quellen
1. https://learn.microsoft.com/en-us/windows/win32/api/taskschd/nf-taskschd-iregisteredtask-put_enabled
2. https://learn.microsoft.com/en-us/windows/win32/taskschd/task-maintenence
3. https://learn.microsoft.com/en-us/previous-versions/windows-server/it-pro/windows-server-2019/remote/remote-desktop-services/rds-vdi-recommendations-2004
