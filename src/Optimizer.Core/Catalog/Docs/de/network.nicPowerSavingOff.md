# Energiesparfunktionen des Netzwerkadapters aus

## Zusammenfassung
Schaltet Energy Efficient Ethernet und Selective Suspend bei LAN-Adaptern aus. Kann Verbindungsabbrüche bei manchen Adaptern beheben. Der Adapter startet neu.

## So funktioniert es
Mit Energy Efficient Ethernet (IEEE 802.3az) schickt der Adapter die Verbindung zwischen zwei Datenpaketen in einen Energiesparzustand, und beide Seiten wachen auf, sobald wieder Daten gesendet werden [1][2]. Selective Suspend setzt einen untätigen Adapter in einen Stromsparzustand [3]. Für beide gibt es in Windows eine Standard-Treibereinstellung [1][3]. Tunero schaltet beide aus, aber nur, wenn der Treiber deines Adapters dafür einen Wert für „aus“ anbietet. Energiesparoptionen, die es nur im Treiber eines bestimmten Herstellers gibt, lässt es in Ruhe. Der Adapter startet neu, damit der Treiber die neuen Werte liest, die Verbindung bricht dabei für einige Sekunden ab. Rückgängig machen stellt jeden Wert wieder her.

## Warum es helfen kann
Das Aufwachen der Verbindung kostet etwas Latenz [2]. In der Praxis wichtiger: Manche Adapter verlieren mit Energy Efficient Ethernet die Verbindung, und der Hersteller empfiehlt als Workaround, es abzuschalten [4].

## Belege
Die Verzögerung beim Aufwachen ist zu klein, um sie in Spielen zu bemerken [2]. Der Nutzen liegt bei weniger Verbindungsabbrüchen, wenn die Hardware solche Probleme hat [4].

## Nachteile & Risiken
Etwas höherer Stromverbrauch. Der Adapter startet beim Anwenden und beim Rückgängigmachen jeweils einmal neu.

## Wann du es nicht nutzen solltest
Wenn deine Verbindung stabil ist und der Stromverbrauch zählt, etwa auf einem Laptop.

## Quellen
1. https://learn.microsoft.com/en-us/windows-hardware/drivers/network/standardized-inf-keywords-for-power-management
2. https://edc.intel.com/content/www/us/en/design/products/ethernet/adapters-and-devices-user-guide/other-power-options
3. https://learn.microsoft.com/en-us/windows-hardware/drivers/network/standardized-inf-keywords-for-ndis-selective-suspend
4. https://www.asus.com/support/faq/1052466
