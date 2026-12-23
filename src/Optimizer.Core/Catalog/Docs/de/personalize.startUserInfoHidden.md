# Start: Name und Profilbild ausblenden

## Zusammenfassung
Das Startmenü zeigt deinen Kontonamen und dein Bild nicht mehr. Praktisch beim Streamen oder Bildschirmteilen. Richtlinie für Pro, Enterprise und Education, Vorschau bis zum Test.

## So funktioniert es
Das Startmenü zeigt Name und Bild des angemeldeten Kontos. Bei einem Microsoft-Konto ist das oft dein echter Name. Die Richtlinie HideUserInformation = 1 entfernt beides aus dem Startmenü [1]. Microsoft führt sie für Pro, Enterprise und Education auf, bisher unter Windows Insider Preview [1]. Seit dem Update KB5120998 vom August 2026 haben Windows 11 24H2 und 25H2 dafür auch einen Schalter unter **Einstellungen > Personalisierung > Start** [2]. Ändert sich Start nicht sofort, melde dich ab und wieder an.

## Warum es helfen kann
Wer deinen Stream, eine Aufnahme oder deinen geteilten Bildschirm sieht, liest deinen Namen nicht mit, wenn du das Startmenü öffnest.

## Belege
Microsoft beschreibt die Richtlinie [1] und den Schalter [2]. Die Richtlinie selbst ist in einem normalen Windows 11 noch nicht getestet, deshalb ist das eine Vorschau. Kein Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
Öffnest du im Startmenü das Kontomenü, stehen deine Kontodaten dort weiterhin [3]. Dein Name kann auch an anderen Stellen auftauchen, etwa in den Einstellungen oder in Ordnerpfaden. Der Schalter in den Einstellungen kann gesperrt sein, bis du die Änderung rückgängig machst.

## Wann du es nicht nutzen solltest
Wenn mehrere Personen den PC nutzen und du auf einen Blick sehen willst, wer angemeldet ist.

## Quellen
1. https://learn.microsoft.com/de-de/windows/client-management/mdm/policy-csp-start
2. https://support.microsoft.com/de-de/servicing/os/windows-11/2026/08/kb5120998-windows-11-24h2-25h2-update
3. https://www.elevenforum.com/t/hide-or-show-account-name-and-profile-picture-on-start-menu-in-windows-11.47137/
