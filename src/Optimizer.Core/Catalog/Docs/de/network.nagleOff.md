# Verzögerte TCP-Bestätigungen aus (TcpAckFrequency)

## Zusammenfassung
Windows bestätigt jedes empfangene TCP-Segment sofort, statt zu warten. Betrifft nur TCP-Verbindungen. Wirkung in Spielen umstritten.

## So funktioniert es
Normalerweise bestätigt Windows nur jedes zweite TCP-Segment, oder ein einzelnes Segment, sobald ein 200-ms-Timer abläuft. So gehen weniger Pakete übers Netz [1]. Mit TcpAckFrequency = 1 unter jeder aktiven Netzwerkschnittstelle bestätigt Windows jedes Segment sofort [1]. Das wirkt nach einem Neustart [4]. Der Nagle-Algorithmus ist ein anderer Mechanismus auf der Senderseite: Er hält kleine Pakete zurück, solange frühere Daten noch unbestätigt sind [2]. Programme schalten ihn für ihre eigenen Verbindungen mit der Option TCP_NODELAY ab [3]. Einen Registry-Wert, der Nagle systemweit abschaltet, dokumentiert Microsoft nicht, deshalb setzt Tunero keinen.

## Warum es helfen kann
Schickt ein Spielserver kleine TCP-Nachrichten und wartet auf Bestätigungen, bevor er weitersendet, verkürzen schnellere Bestätigungen diese Wartezeit.

## Belege
Microsoft rät davon ab, den Standardwert zu ändern, ohne die Umgebung sorgfältig zu prüfen [1]. Ob ein Spiel seinen Echtzeitverkehr über TCP oder UDP schickt, hängt vom Spiel ab. UDP kennt keine Bestätigungen, dort wirkt die Einstellung nicht. Messungen, die in aktuellen Spielen einen Gewinn zeigen, kennen wir nicht.

## Nachteile & Risiken
Mehr Bestätigungspakete im Netz, vor allem bei großen Downloads.

## Wann du es nicht nutzen solltest
Nicht nötig, außer ein bestimmtes TCP-Spiel zeigt einen messbaren Vorteil. Der Wert gilt pro Schnittstelle, ein später verbundener Adapter bekommt ihn nicht.

## Quellen
1. https://learn.microsoft.com/en-us/troubleshoot/windows-server/networking/registry-entry-control-tcp-acknowledgment-behavior
2. https://www.rfc-editor.org/rfc/rfc896
3. https://learn.microsoft.com/en-us/windows/win32/winsock/ipproto-tcp-socket-options
4. https://learn.microsoft.com/en-us/troubleshoot/windows-server/networking/slow-performance-copy-data-tcp-server-sockets-api
