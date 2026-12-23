# Microsoft Defender in einer Sandbox

## Zusammenfassung
Microsoft Defender prüft Dateiinhalte in einem eigenen, abgeschotteten Prozess. So kann ein Fehler im Dateiparser nicht das System übernehmen. Braucht einen Neustart.

## So funktioniert es
Microsoft beschreibt dafür die systemweite Umgebungsvariable MP_FORCE_USE_SANDBOX = 1 und einen anschließenden Neustart. Danach läuft neben MsMpEng.exe ein Inhaltsprozess MsMpEngCP.exe [1]. Defender muss im aktiven Modus laufen [1].

## Warum es helfen kann
Sicherheitsforscher haben Wege gefunden, wie Angreifer Defenders Parser für Dateiinhalte ausnutzen könnten. In der Sandbox erreicht so ein Fehler den Rest des Systems nicht [1].

## Belege
Microsoft beschreibt die Funktion [1]. Die Sandbox startet einen zusätzlichen Prozess neben dem Virenschutzmodul [1].

## Nachteile & Risiken
Ein Prozess mehr läuft. Rückgängig entfernt die Variable; nach einem Neustart läuft Defender wieder ohne Sandbox.

## Wann du es nicht nutzen solltest
Wenn du ein anderes Virenschutzprogramm nutzt; dann ist Defender nicht im aktiven Modus und die Einstellung wirkungslos.

## Quellen
1. https://learn.microsoft.com/en-us/defender-endpoint/sandbox-mdav
