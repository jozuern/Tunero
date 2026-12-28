# Laufwerksfehler

## Zusammenfassung
::: variant defect
::: status Problem
Windows konnte in den letzten 30 Tagen einen Teil dieses Laufwerks nicht lesen oder beschreiben: {{disk}}. Sichere jetzt deine Dateien.
:::
::: status Info,Ok,Unknown,Unsupported
Windows konnte in den letzten 30 Tagen einen Teil eines externen oder entfernten Laufwerks nicht lesen oder beschreiben: {{disk}}. Sichere, was darauf liegt.
:::
:::
::: variant fileSystem
::: status Problem,Info
Windows hat in den letzten 30 Tagen Schäden im Dateisystem von {{disk}} gefunden. Sichere deine Dateien und lass Windows das Laufwerk dann prüfen.
:::
:::
::: variant timeouts
::: status Problem,Info
::: if disk
Ein Laufwerk antwortete in den letzten 30 Tagen nicht rechtzeitig ({{count}}). Windows nennt dieses: {{disk}}. Ein lockeres Kabel, das Laufwerk oder sein Treiber kann dahinterstecken.
:::
::: ifnot disk
Ein Laufwerk antwortete in den letzten 30 Tagen nicht rechtzeitig ({{count}}). Windows versuchte es erneut. Ein lockeres Kabel, das Laufwerk oder sein Treiber kann dahinterstecken.
:::
:::
:::
::: variant default
::: status Ok
::: if few
Laufwerke antworteten in den letzten 30 Tagen nur vereinzelt zu spät. Du musst nichts tun.
:::
::: ifnot few
Windows hat in den letzten 30 Tagen keine Laufwerksfehler notiert.
:::
:::
::: status Unknown,Info,Unsupported,Problem
Wir konnten das System-Ereignisprotokoll nicht lesen und wissen deshalb nicht, ob ein Laufwerk Fehler hatte. Scanne noch einmal.
:::
:::

## Warum das wichtig ist
::: variant defect
Was in einem nicht mehr lesbaren Sektor stand, ist verloren. Weitere können folgen, und dann öffnen sich Dateien oder Windows selbst nicht mehr.
:::
::: variant fileSystem
Im Dateisystem steht, wo jede Datei liegt. Als Ursachen für Schäden nennt Microsoft defekte Sektoren und Lese- oder Schreibzugriffe, die nicht ankamen [1].
:::
::: variant timeouts
Antwortet ein Laufwerk nicht, wartet Windows, setzt es dann zurück oder versucht es erneut. Solange hängen Programme. Einzelne Aussetzer gehören laut Microsoft zum normalen Betrieb, häufige deuten auf ein Problem mit dem Laufwerk oder seiner Verbindung hin [2].
:::
::: variant default
Ein Laufwerk, das Fehler meldet, kann ausfallen, und dann ist weg, was darauf liegt. Fällt das früh auf, bleibt noch Zeit für eine Sicherung.
:::

## Wie wir es erkennen
Wir lesen die Laufwerksereignisse der letzten 30 Tage aus dem System-Protokoll: defekte Sektoren und fehlgeschlagene Zugriffe (disk 7 und 154), wiederholte Zugriffe (disk 153), Zurücksetzen und Fehler des Laufwerkscontrollers (129 und 11) und Schäden im Dateisystem (Ntfs 55, 98 und 131). Ein defekter Sektor oder Schaden ist ab dem ersten ein Problem, bei externen Laufwerken ein Hinweis. Späte Antworten sind ein Problem ab dreimal Zurücksetzen, zweimal an einem Tag, fünf Wiederholungen an zwei Tagen oder direkt vor einer unerwarteten Abschaltung. Was Windows zum selben Moment notiert, zählt einmal. Diese Zahlen sind unsere Einschätzung. Windows nummeriert die Laufwerke neu, wenn eines dazukommt: Vergleiche den Namen mit der Datenträgerverwaltung.

## So behebst du es
::: variant defect
1. Sichere die Dateien auf diesem Laufwerk jetzt auf ein anderes Laufwerk oder in die Cloud.
1. Sieh dir in diesem Scan den **Laufwerkszustand** an und teste das Laufwerk mit dem Tool des Herstellers.
1. Prüfe beim Desktop-PC, ob die Kabel des Laufwerks fest stecken.
1. Findet der Test Fehler oder kommen weitere Sektoren dazu, ersetze das Laufwerk.
:::
::: variant fileSystem
1. Sichere die Dateien auf diesem Laufwerk jetzt auf ein anderes Laufwerk oder in die Cloud.
1. Öffne das Terminal als Administrator und führe `chkdsk {{volume}} /scan` aus [1]. Findet es Fehler, die es im laufenden Windows nicht reparieren kann, führe `chkdsk {{volume}} /f` aus. Beim Windows-Laufwerk geschieht das beim nächsten Neustart.
1. Kommen die Schäden wieder, prüfe auch das Laufwerk selbst: den **Laufwerkszustand** in diesem Scan, das Tool des Herstellers und beim Desktop-PC die Kabel.
:::
::: variant timeouts
1. Sichere wichtige Dateien, solange die Ursache nicht feststeht.
1. Prüfe beim Desktop-PC, ob die Kabel der Laufwerke fest stecken, oder steck ein M.2-Laufwerk noch einmal neu ein.
1. Installiere die neueste Firmware für das Laufwerk (mit dem Tool des Herstellers) und den neuesten Chipsatz- oder Speichertreiber vom Hersteller des Mainboards oder PCs.
1. Sieh dir in diesem Scan den **Laufwerkszustand** an. Bleiben die Fehler, teste ein anderes Kabel oder einen anderen Steckplatz.
:::
::: variant default
Nichts zu tun.
:::

## So prüfst du die Behebung
Nutze den PC ein paar Tage normal und starte den Scan dann erneut. Alte Fehler bleiben 30 Tage aufgelistet: Vergleiche das Datum des letzten.

## Quellen
1. https://learn.microsoft.com/en-us/troubleshoot/windows-server/backup-and-storage/troubleshoot-data-corruption-and-disk-errors
2. https://learn.microsoft.com/en-us/archive/blogs/ntdebugging/interpreting-event-153-errors
