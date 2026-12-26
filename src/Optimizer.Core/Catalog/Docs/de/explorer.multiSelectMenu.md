# Mehr als 15 Dateien auf einmal öffnen und drucken

## Zusammenfassung
Öffnen, Drucken und Bearbeiten bleiben im Rechtsklickmenü, auch wenn du mehr als 15 Dateien markierst, bis zu 99 oder deiner Grenze. Bei manchen Dateitypen, etwa Bildern, bleiben sie ohnehin.

## So funktioniert es
Markierst du mehr als 15 Dateien, nimmt der Datei-Explorer Öffnen, Drucken und Bearbeiten aus dem Rechtsklickmenü. Das ist Absicht: So öffnest oder druckst du nicht aus Versehen eine große Zahl von Dateien [1]. Der Wert MultipleInvokePromptMinimum legt diese Grenze fest, der Standard ist 15. Er muss größer sein als die Zahl der Dateien, die du öffnen willst [1]. Tunero setzt 100, damit gehen bis zu 99 Dateien. Du kannst auch eine andere Zahl von 20 bis 200 wählen. Es wirkt, sobald du dich ab- und wieder anmeldest oder den Datei-Explorer neu startest [1].

## Warum es helfen kann
Du öffnest oder druckst eine größere Auswahl in einem Rutsch und musst sie nicht in Gruppen zu 15 aufteilen.

## Belege
Microsoft beschreibt den Wert für Windows 10 [1]. In unserem Test unter Windows 11 26H2 fehlten die Einträge bei 20 Batchdateien und bei 20 Registrierungsdateien. Mit dem Wert waren sie bei den Batchdateien da, und Öffnen öffnete alle 20, auch alle 99. Bei Textdateien und JPG-Bildern zeigte Windows die Einträge auch ohne den Wert. Kein Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
Der Schutz vor Versehen wird schwächer: Ein falscher Klick kann bis zu 99 Dateien öffnen oder drucken, mit einer höheren Zahl noch mehr. Microsoft rät, den Wert nur auf eine vernünftige Zahl zu erhöhen und nur dort, wo es nötig ist [1].

## Wann du es nicht nutzen solltest
Wenn du selten mehr als 15 Dateien auf einmal öffnest.

## Quellen
1. https://learn.microsoft.com/de-de/troubleshoot/windows-client/shell-experience/context-menus-shortened-select-over-15-files
