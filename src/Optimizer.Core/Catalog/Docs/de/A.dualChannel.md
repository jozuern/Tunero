# RAM im Single-Channel
::: status Ok,Unknown,Unsupported
# RAM-Kanäle
:::

## Zusammenfassung
::: variant single
::: status Problem
Es steckt nur ein Speichermodul. Der RAM läuft deshalb im Single-Channel mit halber Bandbreite.
:::
:::
::: variant sameChannel
::: status Problem
Alle Speichermodule stecken im selben Kanal. Der RAM läuft deshalb im Single-Channel mit halber Bandbreite.
:::
:::
::: variant default
::: status Ok
Deine RAM-Module stecken in verschiedenen Kanälen. So erreicht der Speicher seine volle Bandbreite.
:::
::: status Unknown,Info,Unsupported
Windows verrät uns nicht, ob dein RAM beide Kanäle nutzt. Ein Tool wie CPU-Z zeigt es: Bei der Kanalanzahl sollte „Dual“ stehen.
:::
:::

## Warum das wichtig ist
::: goal gaming
Desktop-Prozessoren lesen den Speicher über zwei Kanäle gleichzeitig. Stecken nur in einem Kanal Module, halbiert sich die maximale Speicherbandbreite [1]. In einem Test mit 13 Spielen und einer sehr schnellen Grafikkarte kostete ein Modul statt zwei 8 bis 11 % der FPS, bei einem Ryzen 7 9800X3D nur 2,8 %, weil er dank seines großen Caches seltener auf den Speicher zugreift [3]. Wo die Grafikkarte bremst, ist der Verlust klein [3]. Integrierte Grafik nutzt denselben Speicher und verliert viel mehr: Ein Ryzen 5 2400G schaffte mit zwei Modulen rund 80 % mehr FPS [4]. Zwei Module in den falschen Steckplätzen (beide in Kanal A) sind so langsam wie ein einzelnes.
:::
::: goal everyday,battery,quiet
Desktop-Prozessoren lesen den Speicher über zwei Kanäle gleichzeitig. Stecken nur in einem Kanal Module, halbiert sich die maximale Speicherbandbreite [1]. Das merkst du bei Arbeiten, die viele Daten bewegen, etwa beim Videoschnitt [1], und bei integrierter Grafik, die denselben Speicher mitbenutzt. Zwei Module in den falschen Steckplätzen (beide in Kanal A) sind so langsam wie ein einzelnes.
:::

## Wie wir es erkennen
Wir lesen die Steckplatznamen jedes Moduls (`DeviceLocator` und `BankLabel`) aus Windows aus und ordnen sie über Muster aus dem Katalog den Kanälen zu („ChannelA-DIMM2“ steht zum Beispiel für Kanal A). Verraten die Namen den Kanal nicht, lautet das Ergebnis „Unbekannt“. Ein einzelnes Modul gilt nur dann als Single-Channel, wenn Windows es als normales DIMM oder SODIMM meldet. Alles andere ergibt „Unbekannt“, denn auf dem Mainboard verlöteter Speicher kann intern im Dual-Channel laufen.

## So behebst du es
::: variant single
::: if x3d
Mit diesem Prozessor lohnt es sich nicht, nur dafür Speicher zu kaufen: Ein ähnlicher verlor in Spielen weniger als 3 % [3]. Ein zweites Modul lohnt sich, wenn du mehr Speicher brauchst.

:::
1. Ergänze ein zweites Modul mit gleichem Typ, gleicher Größe und gleicher Geschwindigkeit [1]. Sicherer ist ein passendes Zweier-Kit: Zwei einzeln gekaufte Module laufen nicht immer zusammen [3].
2. Setze es in den Steckplatz, den das Handbuch für zwei Module vorsieht.
:::
::: variant sameChannel
1. Fahre den PC herunter und zieh den Netzstecker.
2. Sieh im Handbuch des Mainboards ({{board}}) nach, welche Steckplätze für zwei Module vorgesehen sind. ASUS nutzt zum Beispiel DIMM_A2 und DIMM_B2 [2], bei den meisten Boards mit vier Steckplätzen sind es der zweite und der vierte von der CPU aus.
3. Setze ein Modul in den anderen Kanal um.
:::
::: variant default
Nutze bei zwei Modulen die Steckplätze, die das Handbuch empfiehlt (oft A2 und B2) [2].
:::

## So prüfst du die Behebung
Starte den Scan erneut. Die Steckplätze sollten zwei verschiedene Kanäle zeigen. Tools wie CPU-Z zeigen „Dual“ als Kanalanzahl.

## Quellen
1. https://www.corsair.com/us/en/explorer/diy-builder/memory/what-is-dual-channel-ram/
2. https://www.asus.com/support/faq/1047257/
3. https://www.tomshardware.com/pc-components/ddr5/single-dimm-ddr5-gaming-works-better-than-you-probably-think-amds-3d-v-cache-chips-drop-less-than-3-percent-one-ddr5-dimm-beats-dual-channel-ddr4-ram
4. https://gamersnexus.net/guides/3244-amd-r5-2400g-memory-kit-benchmarks-and-single-vs-dual-channel
