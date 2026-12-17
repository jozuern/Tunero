# AMD-Software-Einstellungen fürs Spielen

## Zusammenfassung
::: status Info
Diese Einstellungen in AMD Software: Adrenalin Edition sind beim Spielen auf der {{gpu}} wichtig. Tunero erklärt sie, ändern musst du sie selbst in AMD Software.
:::
::: status Ok,Unknown,Problem,Unsupported
Empfohlene Einstellungen in AMD Software fürs Spielen.
:::

## Warum das wichtig ist
Manche Radeon-Funktionen tauschen Bildqualität oder FPS gegen weniger Verbrauch oder ein flüssigeres Bild. Die Standardwerte hängen von der Treiberversion und vom Profil ab, das du bei der Installation gewählt hast. Über AMDs Einstellungsbibliothek (ADLX) lassen sich diese Werte ändern [1]. Das ist aber eine native Bibliothek, die Tunero nicht mitbringt. Darum erklärt Tunero die Einstellungen nur, statt sie zu ändern.

## Wie wir es erkennen
Wir haben eine Radeon-Grafikkarte mit AMD-Treiber gefunden. Workstation-Karten (Radeon Pro, FirePro, Instinct) lassen wir aus, denn die Schritte gelten für AMD Software: Adrenalin Edition.

## So behebst du es
1. Öffne **AMD Software: Adrenalin Edition > Gaming > Grafik** (global oder pro Spiel). Die Menünamen können sich je nach Treiberversion unterscheiden.
2. **Radeon Anti-Lag:** Ein. Laut AMD senkt es den Input-Lag, wenn die GPU bremst, indem es die CPU-Arbeit zeitlich auf die GPU abstimmt [1].
3. **Radeon Chill:** Aus, außer du willst die Framerate für weniger Wärme und Lautstärke begrenzen. Anti-Lag und Chill können nicht gleichzeitig an sein [1].
4. **Radeon Boost:** Aus, wenn dir die niedrigere Auflösung bei schnellen Bewegungen auffällt. Boost erhöht die Framerate, indem es in Bewegung mit geringerer Auflösung rendert.
5. **Auf vertikale Aktualisierung warten:** „Aus, außer von der Anwendung festgelegt“, und **Enhanced Sync** aus, wenn du mit FreeSync Ruckler siehst.
6. **Gaming > Anzeige:** Schalte **AMD FreeSync** für einen FreeSync-Monitor ein.
7. **Aufnahme und Streaming:** Schalte die Sofortwiederholung ab, wenn du sie nicht nutzt; sie nimmt im Hintergrund auf.

## So prüfst du die Behebung
AMD Software zeigt die aktiven Werte pro Spiel. Der Benchmark auf der Seite Zustand misst die Wirkung.

## Quellen
1. https://gpuopen.com/manuals/adlx/adlx-sdk-references/adlx-interfaces/3d-graphics/iadlx3dantilag/setenabled/
