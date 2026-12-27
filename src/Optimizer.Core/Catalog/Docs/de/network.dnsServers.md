# Öffentliche DNS-Server

## Zusammenfassung
Setzt die DNS-Server deiner verbundenen physischen Netzwerkadapter für IPv4 und IPv6 auf einen öffentlichen Anbieter. Das ändert, wie schnell Namen aufgelöst werden, nicht deinen Ping in Spielen.

## So funktioniert es
Jede Verbindung beginnt damit, dass ein Name aufgelöst wird, zum Beispiel der Login-Server eines Spiels. Meist antwortet dabei der DNS-Server deines Routers oder Providers. Tunero trägt für jeden verbundenen physischen Adapter die DNS-Server des gewählten Anbieters ein: die für IPv4 über die Windows-Netzwerkkonfiguration [1], die für IPv6 über die Einstellungen der Schnittstelle [2]. Es nimmt dafür die Adressen, die die Anbieter selbst veröffentlichen [3][4][5][6][7][8]. Die IPv6-Adressen für OpenDNS stammen von der Seite von Cisco Umbrella [7]. Die IPv6-Server bekommt nur ein Adapter, der in dem Moment IPv6 nutzt. Rückgängig machen stellt die vorherige Einstellung jedes Adapters wieder her, für IPv4 und IPv6 getrennt, auch „automatisch“.

## Warum es helfen kann
Ein langsamer oder unzuverlässiger DNS-Server bremst jede neue Verbindung: Launcher, Shopseiten, Matchmaking. Der DNS-Test unter **Problem lösen**, **Netzwerk**, misst, welcher Server an deinem Anschluss am schnellsten antwortet.

## Belege
DNS hilft nur dabei, einen Server zu finden. Sobald das Spiel verbunden ist, spielt DNS keine Rolle mehr, Ping und Framerate bleiben gleich. Deshalb steht die Wirkung bei 0.

## Nachteile & Risiken
Anfragen können weiter an andere Server gehen, etwa an die deines Providers: über ein VPN oder einen anderen virtuellen Adapter, die Tunero nicht anfasst, über einen Adapter, den du später verbindest, oder wenn ein Netz erst nach der Änderung IPv6 anbietet. Ein Browser mit eigener DNS-Einstellung fragt die in Windows eingestellten Server nicht. **Problem lösen**, **Netzwerk**, zeigt die genutzten Server und sagt, wenn andere als die gewählten dabei sind. Der DNS-Server mancher Provider findet nahe Download-Server besser. Firmen- und Schulnetze verlangen eventuell ihren eigenen DNS. Quad9 sperrt Domains, die es als schädlich einstuft [5]. Sehr selten trifft das auch eine harmlose Seite. Die Standardserver von AdGuard DNS blockieren Werbung und Tracker [8]. Manche Seiten oder Apps, die darauf angewiesen sind, funktionieren dann eventuell nicht vollständig.

## Wann du es nicht nutzen solltest
In Firmen- oder Schulnetzen oder wenn der DNS deines Providers im Test schnell ist.

## Quellen
1. https://learn.microsoft.com/en-us/windows/win32/cimwin32prov/setdnsserversearchorder-method-in-class-win32-networkadapterconfiguration
2. https://learn.microsoft.com/en-us/windows/win32/api/netioapi/nf-netioapi-setinterfacednssettings
3. https://developers.cloudflare.com/1.1.1.1/ip-addresses/
4. https://developers.google.com/speed/public-dns/docs/using
5. https://www.quad9.net/service/service-addresses-and-features/
6. https://www.opendns.com/setupguide/
7. https://umbrella.cisco.com/ipv6
8. https://adguard-dns.io/en/public-dns.html
