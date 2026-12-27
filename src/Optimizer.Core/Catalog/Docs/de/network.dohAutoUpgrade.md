# DNS über HTTPS für Cloudflare, Google und Quad9

## Zusammenfassung
Lässt Windows DNS-Anfragen an Cloudflare, Google oder Quad9 verschlüsselt über HTTPS schicken. Nur mit einem dieser Server; unser Test konnte die Verschlüsselung nicht bestätigen.

## So funktioniert es
Windows kennt die DNS-über-HTTPS-Adressen (DoH) dieser Anbieter. Mit AutoUpgrade wechselt Windows von selbst auf DoH, sobald ein Adapter einen dieser bekannten Server nutzt [1][2]. Tunero schaltet AutoUpgrade für ihre IPv4- und IPv6-Adressen mit Set-DnsClientDohServerAddress ein und ändert nicht, ob Windows auf unverschlüsseltes DNS ausweichen darf [2]. Kombiniere die Option mit Cloudflare, Google oder Quad9 als DNS-Server unter **Problem lösen**, **Netzwerk**.

## Warum es helfen kann
Nutzt Windows für diese Server DoH, kann das Netz, in dem du gerade bist (öffentliches WLAN, dein Provider), die Anfragen an sie weder mitlesen noch verändern. Mit welchen Servern du dich danach verbindest, sieht es weiterhin. Anfragen, die Windows an einen anderen DNS-Server schickt, etwa an einen, den ein VPN oder ein anderer Adapter mitbringt, bleiben unverschlüsselt. Darf Windows bei einem Server ausweichen, kann es auch normales DNS nutzen, wenn die verschlüsselte Anfrage scheitert [2].

## Belege
Microsoft beschreibt die Funktion [1][2]. In unserem Test unter Windows 11 meldete Windows AutoUpgrade für alle sechs IPv4-Server als aktiv, die Einstellungen zeigten den Server aber weiter als unverschlüsselt, und am Datenverkehr ließ sich nicht erkennen, ob die Anfragen verschlüsselt waren. Die IPv6-Server gehörten nicht zu diesem Test. Deshalb ist der Tweak noch eine Vorschau, und bei dir können die Einstellungen dasselbe anzeigen. DoH baut zu jedem Server eine HTTPS-Verbindung auf. DNS hilft nur beim Finden von Servern, Ping und Framerate in Spielen bleiben gleich.

## Nachteile & Risiken
Sperrt ein Netz DoH und darf Windows bei diesem Server nicht auf normales DNS ausweichen, werden keine Namen mehr aufgelöst, bis du die Änderung rückgängig machst oder andere DNS-Server wählst. Ist keiner dieser Anbieter als DNS-Server eingetragen, ändert sich nichts.

## Wann du es nicht nutzen solltest
In Firmen- oder Schulnetzen mit eigenem DNS und in Netzen, die verschlüsseltes DNS sperren.

## Quellen
1. https://learn.microsoft.com/en-us/windows-server/networking/dns/doh-client-support
2. https://learn.microsoft.com/en-us/powershell/module/dnsclient/set-dnsclientdohserveraddress
