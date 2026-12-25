# Updates nur nachts, von 2 bis 8 Uhr

## Zusammenfassung
Windows Update startet Downloads, Installationen und Neustarts nur zwischen 2 und 8 Uhr. Ein PC, der nachts immer aus ist, bekommt von selbst keine Updates. Pro, Enterprise und Education.

## So funktioniert es
Normalerweise haben Download und Installation keine feste Zeit, und Windows startet außerhalb der Nutzungszeit neu [2]. Die Richtlinie „Configure maintenance windows for automatic updates“ (Wartungsfenster für automatische Updates) lässt diese Schritte nur in einem Zeitraum beginnen, den du festlegst [1][3]. Was im Zeitraum begonnen hat, kann über sein Ende hinaus laufen [3]. Tunero setzt ein Fenster, das jeden Tag um 02:00 Uhr beginnt und 6 Stunden dauert, für Download, Installation und Neustart. Nötig ist Windows 11 24H2 mit dem Update KB5077181 oder neuer [1].

## Warum es helfen kann
Große Updates beginnen nachts und nicht abends beim Spielen, und auch der Neustart dafür kommt nachts.

## Belege
Microsoft dokumentiert die Richtlinie [1]. Die Wirkung im Alltag ist noch nicht getestet, deshalb ist der Tweak eine Vorschau. Keine Messung zeigt eine höhere Framerate: Er hält Updates nur von der Zeit fern, in der du spielst.

## Nachteile & Risiken
Der PC muss nachts an und wach sein. Ist er jede Nacht aus oder im Energiesparmodus, warten Sicherheitsupdates, auch die für Microsoft Defender aus Windows Update [3], bis du sie selbst startest. Die Einstellungen zeigen, dass eine Richtlinie die Updates verwaltet, bis du den Tweak rückgängig machst.

## Wann du es nicht nutzen solltest
Auf den meisten PCs: Microsoft hat das für Kiosk-PCs und Maschinen vorgesehen und rät bei PCs, an denen Menschen arbeiten, zum üblichen Update-Verhalten [3]. Ist deiner nachts aus, passt „Keine Update-Neustarts von 8 bis 2 Uhr“ besser.

## Quellen
1. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-update
2. https://learn.microsoft.com/en-us/windows/deployment/update/waas-restart
3. https://learn.microsoft.com/en-us/windows/deployment/update/enforce-update-compliance-maintenance-windows
