# Windows-Apps: kein Mitlesen in anderen Fenstern

## Zusammenfassung
Windows-Apps (Store und andere App-Pakete) können keinen Text mehr aus der App im Vordergrund lesen. Desktopprogramme betrifft das nicht. Pro, Enterprise und Education.

## So funktioniert es
Windows kann Apps Zugriff auf den Text der App geben, die du gerade benutzt. Die Richtlinie LetAppsAccessForegroundText legt fest, ob Windows-Apps das dürfen. Ab Werk entscheidest du selbst. Tunero setzt sie auf „Verweigern erzwingen“ (2), dann bekommen Windows-Apps keinen Zugriff [1]. Sie gilt nur für Windows-Apps. Desktopprogramme wie die meisten Spiele, Launcher und Browser sind nicht betroffen. Starte eine App neu, die bei der Änderung offen war.

## Warum es helfen kann
Eine installierte Windows-App kann nicht in einem anderen Fenster mitlesen, etwa in einem Chat oder einer E-Mail.

## Belege
Microsoft beschreibt die Richtlinie und führt sie für Pro, Enterprise und Education auf [1]. Eine reine Datenschutzeinstellung, ohne Einfluss auf Framerate oder Latenz. Sie bleibt eine Vorschau, bis ein Test gezeigt hat, welche Werkzeuge von Windows selbst damit nicht mehr gehen, etwa KI-Funktionen, die mit dem Text auf dem Bildschirm arbeiten.

## Nachteile & Risiken
Windows-Apps, die mit dem Text des aktuellen Fensters arbeiten, ihn zum Beispiel übersetzen oder vorlesen, können das eventuell nicht mehr. In den Einstellungen kannst du es einzelnen Apps erst wieder erlauben, wenn du die Änderung rückgängig machst.

## Wann du es nicht nutzen solltest
Wenn du eine Windows-App nutzt, die Text aus anderen Fenstern lesen oder verarbeiten soll.

## Quellen
1. https://learn.microsoft.com/de-de/windows/client-management/mdm/policy-csp-privacy
