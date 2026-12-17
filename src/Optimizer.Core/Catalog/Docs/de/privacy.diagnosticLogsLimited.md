# Diagnoseprotokolle und Speicherabbilder begrenzen

## Zusammenfassung
Windows sammelt keine zusätzlichen Diagnoseprotokolle und keine vollständigen Speicherabbilder mehr. Das gilt nur, wenn du optionale Diagnosedaten sendest.

## So funktioniert es
Tunero aktiviert die Richtlinien „Diagnoseprotokollsammlung einschränken“ und „Absturzabbildsammlung einschränken“ [1]. Die Windows-Fehlerberichterstattung sendet dann nur noch Kernel-Minidumps und Triage-Abbilder im Benutzermodus. Beide Richtlinien greifen nur, wenn der PC optionale Diagnosedaten sendet.

## Warum es helfen kann
Wenn du optionale Diagnosedaten sendest, verlassen weniger Daten diesen PC. Kein messbarer Einfluss auf die Leistung.

## Belege
Datenschutzeinstellung; sie ändert weder Framerate noch Latenz.

## Nachteile & Risiken
Microsoft bekommt weniger Details, um Abstürze auf deinem PC zu analysieren.

## Wann du es nicht nutzen solltest
Wenn der Microsoft-Support dich um vollständige Diagnosedaten bittet. Sendest du nur erforderliche Diagnosedaten, ändert sich nichts.

## Quellen
1. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-system
