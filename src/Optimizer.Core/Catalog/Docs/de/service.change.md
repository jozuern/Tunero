# Starttyp eines Dienstes ändern

## Zusammenfassung
Ändert, wann dieser Dienst startet: automatisch mit Windows, etwas später, bei Bedarf (Manuell) oder nie (Deaktiviert). Nur „Deaktiviert“ beendet ihn auch sofort.

## So funktioniert es
Tunero ändert den Starttyp über den Dienststeuerungs-Manager [1], so wie in der Konsole Dienste. Automatisch startet den Dienst mit Windows, Automatisch (verzögert) nach den anderen; bei Diensten einer Gruppe mit fester Startreihenfolge lässt Windows das nicht zu [2]. Auf Manuell startet ihn ein Programm, ein anderer Dienst, der ihn braucht, oder Windows selbst bei einem Ereignis, etwa einem neuen Gerät [3]. Ein deaktivierter Dienst lässt sich gar nicht starten [1].

Ob der Dienst mit Windows startet, ändert sich ab dem nächsten Neustart. Deaktiviert gilt sofort: Tunero beendet den Dienst auch gleich. Braucht ihn gerade ein anderer laufender Dienst, läuft er bis zum Neustart weiter.

Manche Dienste gibt es einmal pro Konto: Windows erstellt sie bei der Anmeldung aus einer Vorlage [4]. Tunero ändert die Vorlage, die Änderung gilt also für jedes Konto ab seiner nächsten Anmeldung.

Rückgängig machen stellt den Starttyp und den verzögerten Start wieder her und auch, ob der Dienst lief.

## Warum es helfen kann
Dienste, die mit Windows starten, belegen RAM und können im Hintergrund arbeiten. Bei Bedarf laufen sie nur, wenn etwas sie braucht.

## Belege
Die meisten Dienste nutzen im Leerlauf fast keine CPU-Zeit, deshalb lässt sich auf die Framerate meist kein Effekt messen.

## Nachteile & Risiken
Was einen deaktivierten Dienst braucht, funktioniert nicht mehr: Programme, Funktionen von Windows und andere Dienste. Die Bestätigung nennt diese Dienste. Manuell ist die sicherere Wahl.

Von den eigenen Diensten von Windows lassen sich die auf Manuell stellen, die Tunero erklärt. Alles andere braucht bei ihnen „Riskante Änderungen erlauben“ in den Einstellungen. Dienste, die Anmeldung, Netzwerk, Schutz des PCs, Updates oder Laufwerke brauchen, ändert Tunero nie, und auch nicht, was diese zum Starten brauchen. Bei einigen Diensten lehnt auch Windows selbst Änderungen ab [5]. Welche Dienste an bleiben sollten, listet Microsoft in seinem Leitfaden für Windows IoT Enterprise auf [6].

## Wann du es nicht nutzen solltest
Bei Diensten, die du nicht kennst. Bist du unsicher, nimm Manuell statt Deaktiviert.

## Quellen
1. https://learn.microsoft.com/en-us/windows/win32/api/winsvc/nf-winsvc-changeserviceconfigw
2. https://learn.microsoft.com/en-us/windows/win32/api/winsvc/ns-winsvc-service_delayed_auto_start_info
3. https://learn.microsoft.com/en-us/windows/win32/services/service-trigger-events
4. https://learn.microsoft.com/en-us/windows/application-management/per-user-services-in-windows
5. https://learn.microsoft.com/en-us/windows/win32/api/winsvc/ns-winsvc-service_launch_protected_info
6. https://learn.microsoft.com/en-us/windows/iot/iot-enterprise/optimize/services
