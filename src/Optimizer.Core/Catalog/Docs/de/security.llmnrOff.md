# LLMNR aus

## Zusammenfassung
Windows fragt Geräte im Netz nicht mehr nach Namen, die DNS nicht fand (LLMNR). Angreifer im öffentlichen WLAN können darüber Anmeldungen abfangen. Drucker oder NAS brauchen eventuell ihre IP-Adresse.

## So funktioniert es
LLMNR schickt Namensanfragen per Multicast an andere Geräte im selben Subnetz und funktioniert ohne DNS-Server [1]. Mit der Richtlinie „Multicastnamensauflösung deaktivieren“ (EnableMulticast = 0) ist LLMNR auf allen Netzwerkadaptern aus [1].

## Warum es helfen kann
Ein Angreifer im selben Netz, etwa im öffentlichen WLAN, kann diese Anfragen beantworten, als wäre er das gesuchte Gerät. Verlangt dieses Gerät eine Anmeldung, schickt Windows dann deinen Benutzernamen und den Hash deines Passworts an den Angreifer, der ihn offline knacken kann [2]. Mit LLMNR aus gibt es keine solchen Anfragen mehr.

## Belege
Eine von Microsoft beschriebene Windows-Richtlinie [1]. MITRE ATT&CK nennt das Abschalten von LLMNR, wo es nicht gebraucht wird, als Schutz gegen diesen Angriff [2]. Kein Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
Geräte, die nur über LLMNR gefunden werden, etwa manche Drucker oder NAS im Heimnetz ohne DNS-Namen, brauchen eventuell ihre IP-Adresse.

## Wann du es nicht nutzen solltest
Wenn du Geräte im Heimnetz über ihren Namen erreichst und das nicht mehr klappt.

## Quellen
1. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-admx-dnsclient
2. https://attack.mitre.org/techniques/T1557/001/
