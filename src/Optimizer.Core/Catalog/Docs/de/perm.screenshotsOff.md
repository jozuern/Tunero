# Windows-Apps: keine Screenshots anderer Fenster

## Zusammenfassung
Windows-Apps (Store und andere App-Pakete) können andere Fenster oder den Bildschirm nicht mehr selbst aufnehmen und den Aufnahmerahmen nicht ausblenden. Desktopprogramme betrifft das nicht. Ab Pro.

## So funktioniert es
Windows erlaubt Apps, andere Fenster oder ganze Bildschirme aufzunehmen, und eine App kann den Rahmen ausblenden, der eine laufende Aufnahme anzeigt. Zwei Richtlinien regeln das für Windows-Apps: LetAppsAccessGraphicsCaptureProgrammatic legt fest, ob Windows-Apps Screenshots von verschiedenen Fenstern oder Bildschirmen machen dürfen. LetAppsAccessGraphicsCaptureWithoutBorder legt fest, ob sie den Rahmen dabei ausschalten dürfen [1]. Tunero setzt beide auf „Verweigern erzwingen“ (2). Windows-Apps können dann weder das eine noch das andere, und die passenden Schalter unter Einstellungen > Datenschutz und Sicherheit sind gesperrt [1]. Eine App, die gerade offen ist, merkt die Änderung erst, wenn du sie schließt und neu startest [1]. Desktopprogramme wie die meisten Spiele, Launcher, OBS und Browser sind nicht betroffen.

## Warum es helfen kann
Eine installierte Windows-App kann nicht mehr auf eigene Faust aufnehmen, was andere Fenster zeigen, und eine Aufnahme läuft nie mehr ohne ihren Rahmen.

## Belege
Microsoft beschreibt beide Richtlinien [1] und führt sie für Windows 11 Pro, Enterprise und Education auf [1]. Eine reine Datenschutzeinstellung, ohne Einfluss auf Framerate oder Latenz. Sie bleibt eine Vorschau, bis ein Test gezeigt hat, dass die Aufnahmewerkzeuge von Windows selbst, etwa das Snipping Tool und die Xbox Game Bar, weiter funktionieren.

## Nachteile & Risiken
Windows-Apps, die für dich den Bildschirm aufnehmen, etwa Screenshot- oder Meeting-Apps aus dem Store, können das nicht mehr. Die Schalter in den Einstellungen bleiben gesperrt, bis du die Änderung rückgängig machst.

## Wann du es nicht nutzen solltest
Wenn du mit einer Windows-App aus dem Store Screenshots machst oder deinen Bildschirm teilst.

## Quellen
1. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-privacy
