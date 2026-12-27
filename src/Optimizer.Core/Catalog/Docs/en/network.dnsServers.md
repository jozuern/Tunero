# Public DNS servers

## Summary
Sets the DNS servers of your connected physical network adapters, for IPv4 and IPv6, to a public resolver. Changes how fast names are looked up, not your ping in games.

## How it works
Every connection starts by looking up a name (for example a game's login server). Usually the router's or provider's DNS server answers. The app sets the DNS servers of each connected physical adapter to the chosen provider: the IPv4 servers through Windows' network configuration [1], the IPv6 servers through its interface settings [2]. It uses the addresses the providers publish [3][4][5][6][7][8]; the IPv6 addresses for OpenDNS come from the page of Cisco Umbrella [7]. The IPv6 servers are set only on an adapter that uses IPv6 at that moment. Undo restores the previous setting of each adapter, separately for IPv4 and IPv6, including "automatic".

## Why it can help
A slow or unreliable DNS server delays every new connection: launchers, store pages, matchmaking. The DNS benchmark under **Fix a problem**, **Network**, measures which server answers fastest from your connection.

## Evidence
DNS is only used to find a server. Once the game is connected, DNS plays no role, so ping and frame rate do not change. That is why the impact is 0.

## Trade-offs & risks
Lookups can still go to other servers, such as your provider's: over a VPN or another virtual adapter, which the app leaves alone, over an adapter you connect later, or when a network starts to offer IPv6 after the change. A browser with its own DNS setting does not ask the servers set in Windows. **Fix a problem**, **Network**, shows the servers in use and says when others than the chosen ones are among them. Some providers' DNS servers find nearby download servers better. Company or school networks may require their own DNS. Quad9 blocks domains it rates as malicious [5], which very rarely affects a legitimate site. AdGuard DNS's default servers block ads and trackers [8]: some sites or apps that rely on them may not work fully.

## When not to use it
In company or school networks, or if your provider's DNS is fast in the benchmark.

## Sources
1. https://learn.microsoft.com/en-us/windows/win32/cimwin32prov/setdnsserversearchorder-method-in-class-win32-networkadapterconfiguration
2. https://learn.microsoft.com/en-us/windows/win32/api/netioapi/nf-netioapi-setinterfacednssettings
3. https://developers.cloudflare.com/1.1.1.1/ip-addresses/
4. https://developers.google.com/speed/public-dns/docs/using
5. https://www.quad9.net/service/service-addresses-and-features/
6. https://www.opendns.com/setupguide/
7. https://umbrella.cisco.com/ipv6
8. https://adguard-dns.io/en/public-dns.html
