# Schnellere Untermenüs

## Zusammenfassung
Untermenüs öffnen sich nach 100 ms oder der Zeit, die du wählst, statt nach 400 ms, wenn die Maus auf einem Menüeintrag mit Pfeil ruht. Wirkt sofort, ohne Neuanmeldung.

## So funktioniert es
Ruht der Mauszeiger auf einem Menüeintrag mit Untermenü, wartet Windows kurz, bevor es das Untermenü öffnet. Tunero setzt diese Wartezeit über die dokumentierte Funktion SystemParametersInfo (SPI_SETMENUSHOWDELAY) auf 100 ms und lässt Windows sie in deinem Profil speichern. Die Änderung wirkt sofort und bleibt erhalten [1]. Du kannst auch eine andere Zeit von 0 bis 350 ms wählen; Windows selbst wartet 400 ms [2]. Rückgängig setzt den vorherigen Wert wieder ein.

## Warum es helfen kann
Menüs mit Untermenüs, etwa das klassische Kontextmenü und die Menüs älterer Programme, klappen schneller auf und reagieren direkter.

## Belege
Die Leistung bleibt unberührt, es ändert sich nur die Wartezeit bis zum Untermenü. Die Einstellung selbst ist dokumentiert [1].

## Nachteile & Risiken
Untermenüs gehen auch auf, wenn der Zeiger nur darüberfährt. Manche empfinden das als unruhig, umso mehr, je kürzer die Zeit ist.

## Wann du es nicht nutzen solltest
Wenn sich Untermenüs für dich schon zu schnell öffnen.

## Quellen
1. https://learn.microsoft.com/de-de/windows/win32/api/winuser/nf-winuser-systemparametersinfow
2. https://learn.microsoft.com/en-us/previous-versions/windows/it-pro/windows-2000-server/cc978617(v=technet.10)
