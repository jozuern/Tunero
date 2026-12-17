# Windows Ink-Arbeitsbereich aus

## Zusammenfassung
Schaltet den Windows Ink-Arbeitsbereich aus, das Stiftmenü für Notizen und Bildschirmskizzen. Pro, Enterprise und Education.

## So funktioniert es
Die Richtlinie AllowWindowsInkWorkspace kennt drei Werte: 0 sperrt den Ink-Arbeitsbereich, 1 schaltet ihn ein, aber nicht auf dem Sperrbildschirm, 2 schaltet ihn überall ein (Standard) [1]. Tunero setzt 0 [1].

## Warum es helfen kann
Auf PCs ohne Stift brauchst du die Funktion nicht. Auf Stift-PCs öffnet die Stifttaste sie nicht mehr versehentlich.

## Belege
Microsoft beschreibt die Richtlinie [1]. Kein Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
Stiftkürzel, die den Ink-Arbeitsbereich öffnen, tun nichts mehr.

## Wann du es nicht nutzen solltest
Wenn du einen Stift mit dem Ink-Arbeitsbereich nutzt.

## Quellen
1. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-windowsinkworkspace
