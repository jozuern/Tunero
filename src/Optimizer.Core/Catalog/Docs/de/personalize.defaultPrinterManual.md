# Standarddrucker bleibt, wie du ihn festlegst

## Zusammenfassung
Windows stellt deinen Standarddrucker nicht mehr von selbst auf den zuletzt benutzten um.

## So funktioniert es
Mit der Richtlinie „Windows-Verwaltung des Standarddruckers deaktivieren“ (LegacyDefaultPrinterMode = 1) kümmert sich Windows nicht mehr selbst um den Standarddrucker [1].

## Warum es helfen kann
Druckaufträge gehen an den Drucker, den du als Standard gewählt hast, und nicht an den PDF-Drucker, den du einmal benutzt hast.

## Belege
Microsoft beschreibt die Richtlinie [1]. Kein Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
Wechselst du zwischen Orten mit verschiedenen Druckern, musst du den Standard selbst umstellen.

## Wann du es nicht nutzen solltest
Wenn Windows den Standarddrucker für dich wechseln soll.

## Quellen
1. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-admx-printing
