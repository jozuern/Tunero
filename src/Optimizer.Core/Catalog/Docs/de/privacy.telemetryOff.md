# Telemetrie auf Minimum

## Zusammenfassung
Setzt die Diagnosedaten auf die niedrigste Stufe deiner Edition und deaktiviert den Dienst DiagTrack sowie die Kompatibilitäts- und CEIP-Aufgaben. Auf Insider-Builds nicht verfügbar.

## So funktioniert es
Die Richtlinie AllowTelemetry = 0 fordert „Diagnosedaten aus“ an. Nur Enterprise, Education und Server beachten diese Stufe. Auf Pro zählt der Wert als „Erforderliche Diagnosedaten“ [1][2]. Die Richtlinie sperrt außerdem den Diagnosedaten-Schalter in den Einstellungen [2]. Tunero deaktiviert den Dienst „Benutzererfahrungen und Telemetrie im verbundenen Modus“ (DiagTrack); er stoppt nach dem nächsten Neustart. Außerdem deaktiviert Tunero die Aufgaben Compatibility Appraiser, CEIP, Autochk-Proxy und Datenträgerdiagnose. Aufgaben, die es auf deinem Build nicht gibt, überspringt es.

## Warum es helfen kann
Diese Aufgaben und der Dienst laufen, wann Windows es will, etwa um installierte Programme auf Upgrade-Kompatibilität zu prüfen [1]. Ohne sie entfällt diese Hintergrundarbeit, und Windows sendet weniger Daten.

## Belege
Keine veröffentlichte Messung zeigt einen Effekt auf die FPS. Der Nutzen liegt bei Datenschutz und weniger Hintergrundaufgaben, nicht beim Tempo.

## Nachteile & Risiken
Windows-Insider-Builds verlangen optionale Diagnosedaten, deshalb ist der Tweak auf Insider-PCs gesperrt [3]. Solange die Richtlinie gesetzt ist, zeigen die Einstellungen die Diagnosedaten-Seite als von deiner Organisation verwaltet an. Problembehandlungen und der Feedback-Hub bekommen weniger Informationen.

## Wann du es nicht nutzen solltest
Nicht auf Windows-Insider-Builds und nicht auf PCs, deren Administrator Windows-Update-Berichte braucht.

## Quellen
1. https://learn.microsoft.com/en-us/windows/privacy/configure-windows-diagnostic-data-in-your-organization
2. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-system#allowtelemetry
3. https://learn.microsoft.com/en-us/windows-insider/data-settings
