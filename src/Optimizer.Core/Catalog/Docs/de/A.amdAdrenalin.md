# AMD-Software-Einstellungen fürs Spielen

## Zusammenfassung
::: status Info
AMD Software hat Einstellungen, die beim Spielen auf der {{gpu}} wichtig sind, vor allem FreeSync und Anti-Lag. Tunero kann sie nicht lesen, sieh also einmal selbst nach.
:::
::: status Unknown,Ok,Problem,Unsupported
Wir konnten nicht prüfen, ob AMD Software zu diesem PC passt.
:::

## Warum das wichtig ist
Manche Radeon-Funktionen tauschen Bildqualität oder FPS gegen weniger Verbrauch oder ein flüssigeres Bild. Die Standardwerte hängen von der Treiberversion und vom Profil ab, das du bei der Installation gewählt hast. Über AMDs Einstellungsbibliothek (ADLX) lassen sich diese Werte ändern [1]. Das ist aber eine native Bibliothek, die Tunero nicht mitbringt. Darum erklärt Tunero die Einstellungen nur, statt sie zu ändern.

## Wie wir es erkennen
Wir haben eine dedizierte Radeon-Grafikkarte gefunden. Workstation-Karten (Radeon Pro, FirePro, Instinct) lassen wir aus, denn die Schritte gelten für AMD Software: Adrenalin Edition.

## So behebst du es
Die Menünamen können sich je nach Treiberversion unterscheiden.

1. **Gaming > Anzeige:** Schalte **AMD FreeSync** ein, wenn dein Monitor es unterstützt.
2. **Gaming > Grafik > Radeon Anti-Lag:** Ein. Laut AMD senkt es den Input-Lag, wenn die Grafikkarte bremst [1].
3. **Radeon Chill:** Aus, außer du willst die Framerate für weniger Wärme und Lautstärke begrenzen. Anti-Lag und Chill können nicht gleichzeitig an sein [1].
4. **Radeon Boost:** Aus, wenn dir die niedrigere Auflösung bei schnellen Bewegungen auffällt.
5. **Auf vertikale Aktualisierung warten:** „Aus, außer von der Anwendung festgelegt“. Schalte **Enhanced Sync** aus, wenn du mit FreeSync Ruckler siehst.
6. **Aufnahme und Streaming:** Schalte die Sofortwiederholung ab, wenn du sie nicht nutzt. Sie nimmt im Hintergrund auf.

## So prüfst du die Behebung
AMD Software zeigt die aktiven Werte pro Spiel. Der Benchmark auf der Seite Leistung in Tunero misst die Wirkung.

## Quellen
1. https://gpuopen.com/manuals/adlx/adlx-sdk-references/adlx-interfaces/3d-graphics/iadlx3dantilag/setenabled/
