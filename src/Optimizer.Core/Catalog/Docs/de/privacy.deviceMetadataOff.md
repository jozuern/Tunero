# Kein automatischer Download von Geräte-Apps

## Zusammenfassung
Windows lädt die Hersteller-Apps zu angeschlossenen Geräten, etwa Maus- oder Headset-Software, nicht mehr automatisch. Treiber werden weiter installiert. Keine Wirkung auf die Leistung.

## So funktioniert es
Wenn du ein Gerät anschließt, kann Windows Apps herunterladen, die zu den Gerätemetadaten passen. Tunero schaltet die dokumentierte Richtlinie „Automatischen Download von Anwendungen verhindern, die Gerätemetadaten zugeordnet sind“ ein (Computerkonfiguration > Administrative Vorlagen > System > Geräteinstallation): PreventDeviceMetadataFromNetwork = 1 [1]. Sie hat Vorrang vor der Einstellung im Dialog Geräteinstallationseinstellungen.

## Warum es helfen kann
Windows installiert keine Hersteller-Apps mehr im Hintergrund, die du nie angefordert hast. Die Tools, die du willst, installierst du selbst.

## Belege
Microsoft dokumentiert, dass Windows diese Apps dann nicht herunterlädt [1]. Eine Wirkung auf Spiele wurde nicht gemessen und ist auch nicht zu erwarten.

## Nachteile & Risiken
Neue Mäuse, Tastaturen und Headsets bekommen ihre Hersteller-App nicht automatisch. Installiere sie selbst, wenn du ihre Funktionen brauchst (Beleuchtung, Tastenbelegung, Equalizer). Microsoft führt die Richtlinie für Pro, Enterprise und Education, deshalb bietet die App sie unter Home nicht an.

## Wann du es nicht nutzen solltest
Wenn sich Hersteller-Apps beim Anschließen eines Geräts selbst installieren sollen.

## Quellen
1. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-deviceinstallation
