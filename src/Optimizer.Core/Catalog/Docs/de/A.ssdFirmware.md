# SSD-Firmware

## Zusammenfassung
::: status Problem
{{disk}} mit Firmware {{firmware}}: {{short_de}} Sichere deine Daten und aktualisiere sie.
:::
::: status Info
{{disk}} mit Firmware {{firmware}}: {{short_de}} Eine neuere behebt das.
:::
::: status Ok
{{disk}} läuft mit Firmware {{firmware}}. Sie steht nicht auf unserer Liste der Versionen mit bekanntem Fehler.
:::
::: status Unknown,Unsupported
Wir konnten nicht lesen, welche Firmware deine SSD hat. Das Tool des Laufwerkherstellers zeigt sie.
:::

## Warum das wichtig ist
Die Firmware ist das Programm im Laufwerk selbst. Ein Fehler darin kann ein gesundes Laufwerk langsam machen, Windows abstürzen lassen oder Daten kosten, und keine Windows-Einstellung ändert das. Samsung hat zum Beispiel bestätigt, dass die 980 PRO mit Version 3B2QGXA7 ausfallen kann. Das Update beugt dem vor, rettet aber kein Laufwerk, das schon ausgefallen ist [2].
::: status Problem,Info
Was über deine Version bekannt ist:

{{faults_de}}
::: if derived
Der Hersteller nennt die Version mit der Korrektur, nicht die mit dem Fehler. Dass deine dazugehört, schließen wir aus der Liste seiner Versionen. Nimm es deshalb als Hinweis.
:::
::: if optional
Der Hersteller nennt dieses Update optional.
:::
:::

## Wie wir es erkennen
Wir lesen Modell und Firmware-Version jedes Laufwerks aus Windows [1] und vergleichen sie mit einer Liste von Versionen, deren Fehler der Hersteller bestätigt hat. Nur eine genaue Übereinstimmung zählt. PC-Hersteller verkaufen dieselben Laufwerke mit eigenen Firmware-Nummern, und die stehen nicht auf der Liste.
::: if listDate
Zuletzt geprüft haben wir die Liste am {{listDate}}.
:::
::: status Problem,Info
Hier ist dieser Fehler beschrieben:

{{faultSources}}
:::

## So behebst du es
::: status Problem,Info
1. Sichere zuerst die Dateien auf diesem Laufwerk. Ein Firmware-Update lässt sie normalerweise unangetastet, aber wenn es schiefgeht, sind sie weg.
2. Installiere **{{tool}}** vom Hersteller des Laufwerks: {{toolUrl}}
3. Aktualisiere damit die Firmware auf {{target}} oder neuer. Schließe bei einem Laptop das Netzteil an und schalte den PC nicht aus, solange das Update läuft.
4. Starte den PC neu.

Findet das Tool kein Update, stammt das Laufwerk vielleicht von einem PC-Hersteller. Such dann auf der Supportseite des PCs danach.
:::
::: status Ok,Unknown,Unsupported
Nichts zu tun.
:::

## So prüfst du die Behebung
Starte den Scan erneut.
::: if target
Die Firmware-Version sollte {{target}} oder neuer sein.
:::

## Quellen
1. https://learn.microsoft.com/en-us/windows-hardware/drivers/storage/msft-physicaldisk
2. https://www.pugetsystems.com/support/guides/critical-samsung-ssd-firmware-update/
