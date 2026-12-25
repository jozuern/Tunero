# DNS servers: automatic (from the router)

## Summary
Sets the DNS servers of your connected physical network adapters back to automatic for IPv4 and IPv6, so they come from the router again. Undoes servers set by hand or by another tool.

## How it works
The app clears the DNS server list of each connected physical adapter, which means "obtain DNS server address automatically": the IPv4 list through Windows' network configuration [1], the IPv6 list through its interface settings [2][3]. For IPv6 the app writes an empty list, and Windows then takes the servers of the network again. Virtual adapters, for example those of VPNs, are not changed, and neither are adapters with a fixed IPv4 address (DHCP off): no router hands them DNS servers, so an empty list could leave them without any. Undo restores the servers that were set before, separately for IPv4 and IPv6.

## Why it can help
After trying other DNS servers, this is the quickest way back to the default setting, also when the servers were set by another program.

## Evidence
Documented Windows settings [1][2]. DNS only finds servers; ping and frame rate do not change.

## Trade-offs & risks
Your router or provider decides again which DNS servers you use, and usually your provider then sees the names you look up.

## When not to use it
If you set DNS servers on purpose, for example for a filter or in a company network.

## Sources
1. https://learn.microsoft.com/en-us/windows/win32/cimwin32prov/setdnsserversearchorder-method-in-class-win32-networkadapterconfiguration
2. https://learn.microsoft.com/en-us/windows/win32/api/netioapi/nf-netioapi-setinterfacednssettings
3. https://learn.microsoft.com/en-us/windows/win32/api/netioapi/ns-netioapi-dns_interface_settings
