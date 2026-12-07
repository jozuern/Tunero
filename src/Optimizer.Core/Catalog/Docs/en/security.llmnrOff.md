# LLMNR off

## Summary
Windows stops asking all devices on the local network for names DNS did not find (LLMNR), which attackers on public Wi-Fi can answer to catch sign-ins. A printer or NAS may then need its IP address.

## How it works
LLMNR sends name queries by multicast to other devices on the same subnet and works without a DNS server [1]. With the policy "Turn off multicast name resolution" (EnableMulticast = 0), LLMNR is disabled on all network adapters [1].

## Why it can help
An attacker on the same network, for example in public Wi-Fi, can answer these queries as if it were the device you looked for. If that device needs a sign-in, Windows then sends your user name and password hash to the attacker, who can crack it offline [2]. With LLMNR off, there are no such queries to answer.

## Evidence
A documented Windows policy [1]. MITRE ATT&CK lists turning off LLMNR where it is not needed as a defense against this attack [2]. No effect on frame rate or latency.

## Trade-offs & risks
Devices that are found only by LLMNR, for example some printers or NAS boxes on a home network without DNS names, may need their IP address.

## When not to use it
If you reach devices on your home network by name and that stops working.

## Sources
1. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-admx-dnsclient
2. https://attack.mitre.org/techniques/T1557/001/
