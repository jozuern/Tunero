# Update-Neustarts, wann du willst

## Zusammenfassung
Nach einem monatlichen Update startet Windows erst 7 Tage (oder so viele, wie du wählst) nach dem Fund des Updates von selbst neu. Bis dahin bestimmst du die Zeit. Pro, Enterprise und Education.

## So funktioniert es
Ohne Richtlinie installiert Windows ein Update und startet außerhalb der Nutzungszeit von selbst neu [3]. Die Stichtag-Richtlinie für Qualitätsupdates (englisch "Specify deadline for automatic updates and restarts for quality update") legt einen Stichtag und eine Toleranzzeit fest [1][2]. Tunero setzt SetComplianceDeadlineForQU = 1, ConfigureDeadlineForQualityUpdates = 7, ConfigureDeadlineGracePeriod = 2 und ConfigureDeadlineNoAutoRebootForQualityUpdates = 1, die Option, bis zum Ende der Toleranzzeit nicht automatisch neu zu starten [1]. Windows installiert Updates dann, sobald es sie anbietet, und wartet mit dem Neustart bis zum späteren der beiden Zeitpunkte: 7 Tage nach dem Fund oder 2 Tage nach der Installation [2]. Bis dahin erinnert es dich und lässt dich eine Zeit wählen [2]. Du kannst auch einen anderen Stichtag von 2 bis 30 Tagen wählen (die Richtlinie selbst nimmt 0 bis 30 [1]); die 2 Tage nach der Installation bleiben.

## Warum es helfen kann
Ein automatischer Neustart in der Nacht kann einen langen Download, ein Rendering oder ein laufendes Spiel beenden. Mit der Richtlinie startet etwa eine Woche lang, oder so lange, wie du wählst, nichts neu, außer du willst es.

## Belege
Microsoft beschreibt die Richtlinie für Windows 11 22H2 und neuer [1][2]. Sie hat keinen Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
Ist der Stichtag vorbei, startet Windows nach 15 Minuten Vorwarnung neu, auch in der Nutzungszeit [2]. Starte vorher selbst neu, um das zu vermeiden. Sicherheitskorrekturen wirken erst nach dem Neustart, bei einem späten Stichtag bleiben bekannte Lücken also länger offen. Rückgängig entfernt die Richtlinie.

## Wann du es nicht nutzen solltest
Wenn Windows lieber nachts von selbst neu starten soll oder du wochenlang nie selbst neu startest.

## Quellen
1. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-update
2. https://learn.microsoft.com/en-us/windows/deployment/update/wufb-compliancedeadlines
3. https://learn.microsoft.com/en-us/windows/deployment/update/waas-restart
