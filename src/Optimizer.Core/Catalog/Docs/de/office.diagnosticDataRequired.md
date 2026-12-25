# Microsoft Office: nur erforderliche Diagnosedaten

## Zusammenfassung
Word, Excel und die anderen Office-Apps senden nur noch die erforderlichen Diagnosedaten an Microsoft und keine optionalen Nutzungsdaten. Vorschau: auf privaten PCs noch nicht getestet.

## So funktioniert es
Office sendet Diagnosedaten über seine eigenen Programme in zwei Stufen. Erforderliche Daten sind das Minimum, damit Office sicher, aktuell und funktionsfähig bleibt. Optionale Daten kommen dazu und helfen Microsoft, Produkte zu verbessern. Zusammengefasst können sie auch dazu dienen, Funktionen mit maschinellem Lernen zu trainieren [1]. Ohne die Richtlinie werden laut Microsoft beide Stufen gesendet [1]. Mit einem privaten Konto kannst du die Einstellung auch selbst unter Datei > Konto > Konto-Datenschutz > Einstellungen verwalten prüfen. Der Richtlinienwert sendtelemetry = 1 beschränkt Office auf die erforderliche Stufe [1]. Der Wert 3 („Neither“, keine von beiden) geht weiter: Office sendet dann gar keine Diagnosedaten [1]. Steht er auf diesem PC schon, lässt Tunero ihn stehen und zeigt den Schalter als eingeschaltet. Die Richtlinie gilt für dein Windows-Konto. Schließe danach die Office-Apps und öffne sie neu. Die Einstellung gilt für die Desktop-Apps aus Microsoft-365-Abos, auch aus Personal, und für die Einzelhandelsversionen von Office 2024 [2].

## Warum es helfen kann
Weniger Daten darüber, wie du Office nutzt, gehen an Microsoft. Eine reine Datenschutzeinstellung, Framerate und Latenz ändern sich nicht.

## Belege
Microsoft dokumentiert den Registry-Wert und seine drei Stufen [1]. Die Anleitung richtet sich an Unternehmen. Ob sich jedes Office auf einem privaten PC daran hält, ist noch nicht getestet, deshalb ist das eine Vorschau.

## Nachteile & Risiken
Microsoft bekommt weniger Hinweise, wenn in deinem Office etwas schiefgeht. Erforderliche Dienstdaten für Onlinefunktionen, die du nutzt, werden weiterhin gesendet [1]. Office kann anzeigen, dass eine Organisation diese Einstellung verwaltet. Rückgängig entfernt den Wert wieder.

## Wann du es nicht nutzen solltest
Wenn deine Firma Office auf diesem PC verwaltet: Dann gelten ihre Vorgaben.

## Quellen
1. https://learn.microsoft.com/de-de/microsoft-365-apps/privacy/manage-privacy-controls
2. https://learn.microsoft.com/de-de/microsoft-365-apps/privacy/products-versions-privacy-controls
