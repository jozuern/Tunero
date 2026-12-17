# Selektives USB-Energiesparen aus

## Zusammenfassung
Windows legt im Netzbetrieb ungenutzte USB-Geräte nicht mehr schlafen. Kann helfen, wenn Maus, Headset oder Controller kurz aussetzen.

## So funktioniert es
Beim selektiven Energiesparen schickt Windows USB-Geräte im Leerlauf in den Ruhezustand und weckt sie bei Aktivität wieder auf [1]. Manche Geräte oder Hubs wachen spät oder gar nicht auf. Tunero setzt den Planwert für den Netzbetrieb auf „Deaktiviert“.

## Warum es helfen kann
Eingabegeräte, die spät aufwachen, verpassen die erste Bewegung oder trennen kurz die Verbindung. Ohne Energiesparen bleiben sie dauerhaft aktiv.

## Belege
Auf die FPS hat das keinen Einfluss. Die Option behebt Stabilitätsprobleme mit bestimmten Geräten und bewirkt auf Systemen ohne solche Probleme nichts.

## Nachteile & Risiken
Im Leerlauf steigt der Verbrauch: Ein USB-Gerät, das nie in den Ruhezustand geht, kann den USB-Controller beschäftigt halten und verhindern, dass der Prozessor tiefere Schlafzustände erreicht [1]. Microsoft empfiehlt, das selektive Energiesparen eingeschaltet zu lassen [1]. Nutze die Option also nur, wenn ein Gerät Aussetzer hat. Der Akkubetrieb von Laptops bleibt unverändert.

## Wann du es nicht nutzen solltest
Nicht nötig, wenn deine USB-Geräte ohne Aussetzer funktionieren.

## Quellen
1. https://learn.microsoft.com/en-us/windows-hardware/drivers/usbcon/usb-selective-suspend
