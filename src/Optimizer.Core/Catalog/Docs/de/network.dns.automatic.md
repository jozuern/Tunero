# DNS-Server: automatisch (vom Router)

## Zusammenfassung
Stellt die DNS-Server deiner verbundenen physischen Netzwerkadapter für IPv4 und IPv6 wieder auf automatisch (vom Router). Entfernt Server, die von Hand oder von einem anderen Tool gesetzt wurden.

## So funktioniert es
Die App leert die DNS-Serverliste jedes verbundenen physischen Adapters. Das entspricht „DNS-Serveradresse automatisch beziehen“: die Liste für IPv4 über die Windows-Netzwerkkonfiguration [1], die für IPv6 über die Einstellungen der Schnittstelle [2][3]. Bei IPv6 schreibt Tunero eine leere Liste, dann nimmt Windows wieder die Server des Netzes. Virtuelle Adapter, etwa von VPNs, lässt sie unangetastet, ebenso Adapter mit fester IPv4-Adresse (DHCP aus). Solchen Adaptern teilt kein Router DNS-Server zu, mit leerer Liste hätten sie womöglich gar keinen mehr. Rückgängig stellt die vorher gesetzten Server wieder her, für IPv4 und IPv6 getrennt.

## Warum es helfen kann
Nach dem Ausprobieren anderer DNS-Server ist das der schnellste Weg zurück zur Standardeinstellung, auch wenn ein anderes Programm die Server gesetzt hat.

## Belege
Es sind Windows-Einstellungen, die Microsoft dokumentiert [1][2]. DNS findet nur Server, Ping und Framerate ändern sich nicht.

## Nachteile & Risiken
Dein Router oder Provider bestimmt wieder, welche DNS-Server du nutzt, und meist sieht dann dein Provider die Namen, die du nachschlägst.

## Wann du es nicht nutzen solltest
Wenn du DNS-Server mit Absicht gesetzt hast, etwa für einen Filter oder in einem Firmennetz.

## Quellen
1. https://learn.microsoft.com/en-us/windows/win32/cimwin32prov/setdnsserversearchorder-method-in-class-win32-networkadapterconfiguration
2. https://learn.microsoft.com/en-us/windows/win32/api/netioapi/nf-netioapi-setinterfacednssettings
3. https://learn.microsoft.com/en-us/windows/win32/api/netioapi/ns-netioapi-dns_interface_settings
