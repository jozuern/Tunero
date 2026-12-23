# Microsoft Office: optionale Onlinefunktionen aus

## Zusammenfassung
Schaltet optionale verbundene Erfahrungen in Office ab, etwa Onlinebilder von Bing, 3D-Karten, Onlinevideos und den Office Store für Add-Ins. Vorschau: auf privaten PCs noch nicht getestet.

## So funktioniert es
Einige Office-Funktionen nutzen Onlinedienste, die nicht zur Office-Lizenz selbst gehören, viele davon mit Bing. Microsoft nennt sie optionale verbundene Erfahrungen. Dazu gehören 3D-Karten, Kartendiagramme, das Einfügen von Onlinebildern, der PowerPoint-Schnellstarter, das Einfügen von Onlinevideos, die Wetterleiste in Outlook und der Office Store [2]. Der Richtlinienwert controllerconnectedservicesenabled = 2 schaltet diese Gruppe ab [1]. Er gilt für dein Windows-Konto. Schließe danach die Office-Apps und öffne sie neu. Er gilt für die Desktop-Apps aus Microsoft-365-Abos, auch aus Personal, und für die Einzelhandelsversionen von Office 2024 [3].

## Warum es helfen kann
Office schickt über diese Funktionen keine Suchbegriffe an Bing und andere Dienste. Framerate und Latenz ändern sich nicht.

## Belege
Microsoft dokumentiert den Registry-Wert [1] und führt die Funktionen auf [2]. Die Seiten richten sich an Unternehmen. Die Wirkung auf einem privaten PC ist noch nicht getestet, deshalb ist das eine Vorschau.

## Nachteile & Risiken
Die genannten Funktionen gehen nicht mehr, ihre Schaltflächen sind ausgegraut oder zeigen eine Meldung [1]. Das Speichern auf OneDrive und die gemeinsame Arbeit an einem Dokument gehören zu einer anderen Gruppe und bleiben [1]. Mit einem privaten Microsoft-Konto ändert der Tweak eventuell wenig: Microsoft beschreibt diese Gruppe für Geschäfts-, Schul- und Unikonten und zählt manche Funktionen wie 3D-Karten und Kartendiagramme nur dort zu den optionalen [4]. Rückgängig entfernt den Wert wieder.

## Wann du es nicht nutzen solltest
Wenn du Onlinebilder, Videos oder Karten einfügst oder Add-Ins aus dem Office Store holst.

## Quellen
1. https://learn.microsoft.com/de-de/microsoft-365-apps/privacy/manage-privacy-controls
2. https://learn.microsoft.com/de-de/microsoft-365-apps/privacy/optional-connected-experiences
3. https://learn.microsoft.com/de-de/microsoft-365-apps/privacy/products-versions-privacy-controls
4. https://learn.microsoft.com/de-de/microsoft-365-apps/privacy/connected-experiences
