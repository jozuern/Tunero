# Öffentliche DNS-Server

## Zusammenfassung
Setzt die IPv4-DNS-Server deiner verbundenen physischen Netzwerkadapter auf einen öffentlichen Anbieter. Das ändert, wie schnell Namen aufgelöst werden, nicht deinen Ping in Spielen.

## So funktioniert es
Jede Verbindung beginnt damit, dass ein Name aufgelöst wird, zum Beispiel der Login-Server eines Spiels. Meist antwortet dabei der DNS-Server deines Routers oder Providers. Tunero trägt für jeden verbundenen physischen Adapter den gewählten Anbieter als IPv4-DNS-Server ein, über die Windows-Netzwerkkonfiguration [1], und nimmt dafür die Adressen, die die Anbieter selbst veröffentlichen [2][3][4][5][6]. Virtuelle Adapter, etwa von VPNs oder virtuellen Maschinen, bleiben unberührt, ein VPN behält also seinen eigenen DNS. IPv6-DNS-Server, die dein Router verteilt, bleiben eingetragen und Windows kann sie weiter nutzen. Rückgängig machen stellt die vorherige Einstellung wieder her, auch „automatisch“ (DHCP). Ein Adapter, den du später verbindest, bekommt die Server nicht.

## Warum es helfen kann
Ein langsamer oder unzuverlässiger DNS-Server bremst jede neue Verbindung: Launcher, Shopseiten, Matchmaking. Der DNS-Test auf der Seite Tools (Tab Netzwerk) misst, welcher Server an deinem Anschluss am schnellsten antwortet.

## Belege
DNS hilft nur dabei, einen Server zu finden. Sobald das Spiel verbunden ist, spielt DNS keine Rolle mehr, Ping und Framerate bleiben gleich. Deshalb steht die Wirkung bei 0.

## Nachteile & Risiken
Der DNS-Server mancher Provider findet nahe Download-Server besser. Firmen- und Schulnetze verlangen eventuell ihren eigenen DNS. Quad9 sperrt Domains, die es als schädlich einstuft [4]. Sehr selten trifft das auch eine harmlose Seite. Die Standardserver von AdGuard DNS blockieren Werbung und Tracker [6]. Seiten oder Apps, die darauf angewiesen sind, funktionieren dann nicht vollständig.

## Wann du es nicht nutzen solltest
In Firmen- oder Schulnetzen oder wenn der DNS deines Providers im Test schnell ist.

## Quellen
1. https://learn.microsoft.com/en-us/windows/win32/cimwin32prov/setdnsserversearchorder-method-in-class-win32-networkadapterconfiguration
2. https://developers.cloudflare.com/1.1.1.1/ip-addresses/
3. https://developers.google.com/speed/public-dns/docs/using
4. https://www.quad9.net/service/service-addresses-and-features/
5. https://www.opendns.com/setupguide/
6. https://adguard-dns.io/en/public-dns.html
