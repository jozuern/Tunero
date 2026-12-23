# Microsoft Edge: keine Tipps, Empfehlungen und Acrobat-Angebote

## Zusammenfassung
Schaltet Spotlight-Hintergründe und Tipps zu Microsoft-Diensten aus. Funktionsempfehlungen und Adobe-Schaltfläche im PDF-Viewer verschwinden nur in Profilen ohne Microsoft-Konto.

## So funktioniert es
SpotlightExperiencesAndRecommendationsEnabled = 0 schaltet angepasste Hintergründe, Vorschläge, Benachrichtigungen und Tipps zu Microsoft-Diensten ab [1]. ShowRecommendationsEnabled = 0 stoppt Dialoge, Flyouts und Banner, die Edge-Funktionen empfehlen [2]. ShowAcrobatSubscriptionButton = 0 blendet die Schaltfläche im PDF-Viewer aus, die Adobe-Abos anbietet [3]. Die erste Richtlinie gilt auch für Profile mit Microsoft-Konto. Die anderen beiden wendet Edge laut Microsoft seit Version 116 in solchen Profilen nicht an [4], dort gilt weiter deine eigene Einstellung.

## Warum es helfen kann
Weniger Einblendungen und Angebote beim Surfen. Die Einstellung betrifft Datenschutz und Komfort, Framerate und Latenz ändern sich nicht.

## Belege
Es sind Edge-Richtlinien, die Microsoft dokumentiert [1][2][3].

## Nachteile & Risiken
Edge weist dich nicht mehr auf neue Funktionen hin. Da es Richtlinien sind, meldet sich Edge im Menü und in den Einstellungen als „von deiner Organisation verwaltet“, und der passende Schalter in den Edge-Einstellungen ist gesperrt. Mit Rückgängig verschwinden die Richtlinien wieder.

## Wann du es nicht nutzen solltest
Wenn du die Funktionstipps von Edge magst.

## Quellen
1. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies/spotlightexperiencesandrecommendationsenabled
2. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies/showrecommendationsenabled
3. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies/showacrobatsubscriptionbutton
4. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies
