# Einstellungen des Energiesparplans

## Zusammenfassung
Eine Einstellung des aktiven Energiesparplans, auch eine von Windows ausgeblendete, auf einem Wert, den Windows dafür zulässt, getrennt für Netz- und Akkubetrieb.

## So funktioniert es
Ein Energiesparplan von Windows enthält viele Einstellungen. Die meisten blendet Windows in den Energieoptionen aus, und jede hat einen Wert für den Netzbetrieb und einen für den Akkubetrieb. Tunero schreibt den gewählten Wert in den Plan, der gerade aktiv ist, und aktiviert den Plan erneut, damit Windows ihn sofort übernimmt [1]. Zur Wahl stehen nur Werte, die Windows selbst für die Einstellung nennt. Tunero zeigt den Standardwert für diese Art von Plan [2] und lässt eine Einstellung in Ruhe, die eine Gruppenrichtlinie festlegt [3]. Ob Windows die Einstellung ausblendet, bleibt, wie es ist.

## Warum es helfen kann
Du siehst und änderst, wofür du sonst powercfg und lange Kennungen brauchst, zum Beispiel wie schnell der Prozessor auf Last reagiert oder wie lange ein Laufwerk wartet, bis es ruht. Jede Änderung lässt sich einzeln rückgängig machen.

## Belege
Die Funktionen sind von Microsoft dokumentiert [1][2][3], und viele der Einstellungen beschreibt Microsoft auch, vor allem für PC-Hersteller [4]. Was ein einzelner Wert bewirkt, hängt vom PC ab und ist hier nicht gemessen. Einen Gewinn verspricht Tunero nicht.

## Nachteile & Risiken
Das hängt von der Einstellung ab. Prozessor-Einstellungen können weniger Leistung oder mehr Wärme bedeuten, Bildschirm-Einstellungen einen Bildschirm, der nie ausgeht, Energiespar-Einstellungen einen PC, der nie schläft oder für eine Aufgabe nicht mehr aufwacht. Einstellungen für den Drahtlosadapter oder den Standby können das Netzwerk bremsen oder trennen. Eine Einstellung bestimmt, ob du dich nach dem Standby wieder anmelden musst: Ist sie aus, kann jeder den PC benutzen, der ihn aufweckt. Ein anderer Energiesparplan hat eigene Werte.

## Wann du es nicht nutzen solltest
Wenn du nicht weißt, was eine Einstellung tut, oder dich am Verhalten des PCs nichts stört.

## Quellen
1. https://learn.microsoft.com/en-us/windows/win32/api/powersetting/nf-powersetting-powerwriteacvalueindex
2. https://learn.microsoft.com/en-us/windows/win32/api/powrprof/nf-powrprof-powerreadacdefaultindex
3. https://learn.microsoft.com/en-us/windows/win32/api/powrprof/nf-powrprof-powersettingaccesscheck
4. https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/configure-power-settings
