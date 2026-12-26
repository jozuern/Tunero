# Kürzere Verweilzeit

## Zusammenfassung
Programme, die auf einen ruhenden Mauszeiger warten (Tooltips, Vorschauen), reagieren nach 200 ms oder der Zeit, die du wählst, statt nach 400 ms. Wirkt sofort, ohne Neuanmeldung.

## So funktioniert es
Programme können sich von Windows melden lassen, wenn der Zeiger so lange an einer Stelle ruht, wie es die Verweilzeit des Systems vorgibt (TrackMouseEvent mit HOVER_DEFAULT) [1]. Tunero setzt diese Zeit über die dokumentierte Funktion SystemParametersInfo (SPI_SETMOUSEHOVERTIME) auf 200 ms und lässt Windows sie in deinem Profil speichern [1]. Du kannst auch eine andere Zeit von 50 bis 350 ms wählen. Windows beginnt mit 400 ms [2] und nimmt nichts unter 10 ms [1][3]. Rückgängig setzt den vorherigen Wert wieder ein.

## Warum es helfen kann
In Programmen, die die Verweilzeit des Systems nutzen, erscheinen Tooltips und Hover-Effekte früher.

## Belege
Die Leistung bleibt unberührt, und nur Programme, die die Verweilzeit des Systems nutzen, reagieren darauf [1]. Viele steuern ihre Tooltips mit einer eigenen Zeit.

## Nachteile & Risiken
Tooltips und Hover-Effekte können aufploppen, während du den Zeiger nur über ein Fenster bewegst.

## Wann du es nicht nutzen solltest
Wenn dich Tooltips schon jetzt stören.

## Quellen
1. https://learn.microsoft.com/de-de/windows/win32/api/winuser/nf-winuser-systemparametersinfow
2. https://learn.microsoft.com/de-de/windows/win32/api/winuser/ns-winuser-trackmouseevent
3. https://learn.microsoft.com/de-de/windows/win32/api/winuser/nf-winuser-settimer
