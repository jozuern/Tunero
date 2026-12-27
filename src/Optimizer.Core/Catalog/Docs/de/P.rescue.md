# Wege zurück, wenn Windows nicht startet

## Zusammenfassung
::: status Ok
Die Wiederherstellungsumgebung ist an. Startet Windows nicht, lässt sich dieser PC reparieren, auf einen früheren Stand bringen oder zurücksetzen.
:::
::: status Unknown,Unsupported,Info
Tunero konnte nicht lesen, ob die Wiederherstellungsumgebung an ist.
:::
::: status Problem
Die Wiederherstellungsumgebung ist aus. Startet Windows nicht, gibt es ohne USB-Stick keine Reparatur, keinen Weg zurück und kein Zurücksetzen.
:::

## Warum das wichtig ist
Die Windows-Wiederherstellungsumgebung ist ein kleines zweites Windows mit den Reparaturwerkzeugen. Nach zwei gescheiterten Starts hintereinander öffnet sie sich von selbst [1]. Alles, was hilft, wenn Windows nicht mehr startet, steckt darin: die Starthilfe, die Systemwiederherstellung, die Zeitpunktwiederherstellung, die Eingabeaufforderung und das Zurücksetzen des PCs. Auf einem frischen Windows ist sie an [1]. Verloren geht sie, wenn ein Laufwerk kopiert oder neu aufgeteilt wird oder ein Skript sie abschaltet, um Platz zu sparen.

Die **Zeitpunktwiederherstellung** ist der umfassendste Weg zurück. Windows 11 legt etwa einmal am Tag eine Kopie des ganzen Windows-Laufwerks an und behält jede bis zu drei Tage. Unter Windows Home und unter Windows Pro ohne Organisation ist sie von Haus aus an, wenn das Windows-Laufwerk mindestens 200 GB hat [2]. Sie setzt auch deine eigenen Dateien auf diesem Laufwerk zurück: Was du seit der Kopie geändert hast, ist weg, außer Dateien in OneDrive oder einer anderen Cloud [2].

Die **Systemwiederherstellung** setzt nur Systemdateien und Einstellungen zurück und lässt deine Dateien in Ruhe [3]. Beide teilen sich denselben Platz, und die ältesten Kopien gehen zuerst [2]. Ein Wiederherstellungspunkt, den Tunero vor deiner ersten Änderung angelegt hat, kann deshalb nach einigen Tagen weg sein. Das Rückgängigmachen in Tunero braucht keinen.

## Wie wir es erkennen
Wir lesen den Zustand aus der Einstellungsdatei der Wiederherstellungsumgebung, ob der Computerschutz für das Windows-Laufwerk an ist und wie viele Kopien dieses Laufwerks Windows behält. Die Kopien lassen sich nur mit Administratorrechten auflisten, und Windows sagt nicht, welche seiner Funktionen eine angelegt hat. Ob die Zeitpunktwiederherstellung an ist, lässt sich von hier nicht lesen: Sieh in Einstellungen > System > Wiederherstellung nach.

## So behebst du es
::: status Problem
1. Öffne in Tunero die Seite **Problem lösen** und nutze **Wiederherstellungsumgebung einschalten** (in der einfachen Ansicht: **Reparaturwerkzeuge von Windows einschalten**).
2. Meldet Windows, dass das Abbild fehlt, wurde es gelöscht, oder seine Partition ist weg. Einstellungen > System > Wiederherstellung > „Probleme mit Windows Update beheben“ installiert die aktuelle Windows-Version neu, deine Dateien, Apps und Einstellungen bleiben erhalten [4]. Der Punkt fehlt, solange eine Richtlinie Updates verzögert, auch eine von Tunero [4].
:::
::: status Unknown
Sieh selbst nach: Öffne das Terminal als Administrator und führe `reagentc /info` aus. Beim Status von Windows RE sollte „Enabled“ oder „Aktiviert“ stehen. Steht dort „Disabled“ oder „Deaktiviert“, öffne in Tunero die Seite **Problem lösen** und nutze **Wiederherstellungsumgebung einschalten**.
:::
::: status Ok,Unsupported,Info
Nichts zu tun.
:::
So kommst du zurück, wenn Windows nicht startet: Schalte den PC zweimal ein und aus, während Windows startet, dann öffnet sich die Wiederherstellungsumgebung. Wähle Problembehandlung und dann die Zeitpunktwiederherstellung, oder unter den erweiterten Optionen die Systemwiederherstellung.
::: if encrypted
Das Windows-Laufwerk dieses PCs ist verschlüsselt. Die Wiederherstellungsumgebung fragt nach dem Wiederherstellungsschlüssel, bevor sie zurückgeht [2]. Prüfe jetzt an einem anderen Gerät, ob du ihn hast: https://aka.ms/myrecoverykey
:::

## So prüfst du die Behebung
Scanne noch einmal. Bei „Wiederherstellungsumgebung“ sollte „An“ stehen.

## Quellen
1. https://learn.microsoft.com/en-us/windows-hardware/manufacture/desktop/windows-recovery-environment--windows-re--technical-reference
2. https://learn.microsoft.com/en-us/windows/configuration/point-in-time-restore
3. https://support.microsoft.com/en-us/windows/experience/backup-recovery/recovery-options-in-windows
4. https://support.microsoft.com/de-de/Windows/Deployment/Install-Upgrade/fix-issues-by-reinstalling-the-current-version-of-windows
