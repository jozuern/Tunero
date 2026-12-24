# Altlasten anderer Tools auf den Windows-Standard zurücksetzen

## Zusammenfassung
Setzt die Werte, die ein anderes Tweak-Tool hinterlassen hat, auf den Stand eines frischen Windows zurück. Eine Änderung, die du als Ganzes rückgängig machen kannst.

## So funktioniert es
Jeder Wert in der Liste geht auf seinen Windows-Standard zurück: Eine Richtlinie wird entfernt, eine Einstellung bekommt den Wert, mit dem Windows ausgeliefert wird, und ein Dienst seinen üblichen Starttyp. Der Standard jedes Werts stammt aus der Dokumentation von Microsoft, aus einer Liste der Starttypen je Windows-Version oder aus einer Auslesung von Windows selbst. Die App sichert die Werte zuerst. Lässt sich einer nicht schreiben, nimmt sie auch die anderen zurück, damit nichts halb fertig bleibt.

## Warum es helfen kann
Updates, Virenschutz, der Store oder andere Teile von Windows gehen wieder, wenn sie wegen dieser Werte aus waren. Außerdem verhält sich Windows wieder wie dokumentiert, und der nächste Fehler ist leichter zu finden.

## Belege
Was jeder Wert bewirkt, steht im Ergebnis des Scans dahinter. Zu den Updates schreibt Microsoft, dass jedes monatliche auch die früheren Sicherheitskorrekturen enthält [1]. Ein PC, der eine Weile keine bekam, holt also mit dem nächsten auf. Mehr Bilder pro Sekunde versprechen wir nicht.

## Nachteile & Risiken
Ein Wert kann einen Grund haben, den du nicht kennst: Frag erst, wenn sich jemand anderes um diesen PC kümmert. Dienste, die aus waren, laufen wieder und brauchen etwas Arbeitsspeicher. Ist Windows Update wieder an, installiert es womöglich mehrere Updates und bittet um einen Neustart. Bei aktivem Manipulationsschutz kann Windows verweigern, eine Richtlinie von Defender zu ändern. Die App sagt das dann und ändert nichts.

## Wann du es nicht nutzen solltest
Wenn du einen der Werte mit Absicht gesetzt hast. Auf einem PC, den eine Organisation verwaltet, bietet die App diese Änderung nicht an.

## Quellen
1. https://learn.microsoft.com/en-us/windows/deployment/update/release-cycle
