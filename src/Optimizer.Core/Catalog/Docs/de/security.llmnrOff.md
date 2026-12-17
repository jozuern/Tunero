# LLMNR aus

## Zusammenfassung
Windows fragt Geräte im Netz nicht mehr nach Namen, die DNS nicht fand (LLMNR). Angreifer im öffentlichen WLAN können darüber Anmeldungen abfangen. Drucker oder NAS brauchen eventuell ihre IP-Adresse.

## So funktioniert es
LLMNR schickt Namensanfragen per Multicast an andere Geräte im selben Subnetz und funktioniert ohne DNS-Server [1]. Mit der Richtlinie „Multicastnamensauflösung deaktivieren“ (EnableMulticast = 0) schaltet Tunero LLMNR auf allen Netzwerkadaptern ab [1].

## Warum es helfen kann
Ein Angreifer im selben Netz, etwa im öffentlichen WLAN, kann diese Anfragen beantworten, als wäre er das gesuchte Gerät. Verlangt dieses Gerät eine Anmeldung, schickt Windows dann deinen Benutzernamen und den Hash deines Passworts an den Angreifer, der ihn offline knacken kann [2]. Ist LLMNR aus, gibt es solche Anfragen nicht mehr.

## Belege
Microsoft beschreibt die Richtlinie [1]. MITRE ATT&CK nennt als Schutz gegen diesen Angriff, LLMNR abzuschalten, wo es nicht gebraucht wird [2]. Framerate und Latenz ändern sich nicht.

## Nachteile & Risiken
Geräte, die nur über LLMNR gefunden werden, etwa manche Drucker oder NAS im Heimnetz ohne DNS-Namen, brauchen eventuell ihre IP-Adresse.

## Wann du es nicht nutzen solltest
Wenn du Geräte im Heimnetz über ihren Namen erreichst und das nicht mehr klappt.

## Quellen
1. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-admx-dnsclient
2. https://attack.mitre.org/techniques/T1557/001/
