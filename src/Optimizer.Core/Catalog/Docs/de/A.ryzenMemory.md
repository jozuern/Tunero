# RAM-Geschwindigkeit bei Ryzen

## Zusammenfassung
::: variant aboveSync
Der Speicher läuft mit {{speed}} MT/s und damit über dem Bereich, in dem der Ryzen-Speichercontroller meist synchron arbeitet. Prüfe, ob er auf halben Takt umgeschaltet hat.
:::
::: variant slowKit
Der Speicher läuft mit {{speed}} MT/s und damit unter dem Bereich, in dem Ryzen meist am besten arbeitet ({{low}} bis {{high}} MT/s).
:::
::: variant default
::: status Ok
Der RAM läuft mit {{speed}} MT/s. Damit liegt er nicht über dem Bereich, in dem der Ryzen-Speichercontroller meist synchron arbeitet.
:::
::: status Unknown,Info,Unsupported
::: if speed
Der RAM läuft mit {{speed}} MT/s, unter dem Bereich ab {{low}} MT/s, der zu Ryzen passt. Was deine Module können, wissen wir nicht. Sieh auf ihrem Aufkleber nach.
:::
::: ifnot speed
Wir konnten nicht lesen, wie schnell der RAM läuft. Im Task-Manager steht es unter Leistung > Arbeitsspeicher als „Geschwindigkeit“.
:::
:::
:::

## Warum das wichtig ist
Bei Ryzen sind der Takt des Speichercontrollers und der Takt der Verbindung zwischen den Chips des Prozessors (Infinity Fabric) an den Speichertakt gekoppelt. Für Spiele zählen deshalb Speichergeschwindigkeit und Speicherlatenz.
::: if am4
Bei AM4 berichten Tester häufig, dass der Infinity-Fabric-Takt (FCLK) dem Speichertakt bis etwa DDR4-3600 im Verhältnis 1:1 folgen kann, bei vielen Zen-2- und Zen-3-Prozessoren bis etwa DDR4-3800. Darüber schaltet er meist auf 2:1 um, was Latenz kostet. Diese Grenzen stammen nicht von AMD und unterscheiden sich von Prozessor zu Prozessor.
:::
::: if am5
Bei AM5 berichten Tester häufig, dass der Takt des Speichercontrollers (UCLK) standardmäßig bis etwa DDR5-6000 im Verhältnis 1:1 mit dem Speichertakt läuft. Darüber stellt das BIOS ihn auf halben Takt (1:2), was Latenz kostet. Auch das ist keine AMD-Spezifikation und hängt von Prozessor und BIOS ab.
:::
AMDs offizielle Speicherspezifikation mit zwei Modulen lautet DDR4-3200 bei Ryzen 5000 [1], DDR5-5200 bei Ryzen 7000 [2] und DDR5-5600 bei Ryzen 9000 [3]. Schnellere Takte laufen über ein EXPO- oder XMP-Profil, das AMD als Speicherübertaktung beschreibt [4]. Mit vier DDR5-Modulen gibt AMD DDR5-3600 an [2][3].

## Wie wir es erkennen
Wir lesen die eingestellte Speichergeschwindigkeit aus und ermitteln die Nenngeschwindigkeit aus den Teilenummern der Module. Das untere Ende des Bereichs ist AMDs offizielle Geschwindigkeit für zwei Module bei Ryzen 5000 (DDR4-3200) [1] und Ryzen 7000 (DDR5-5200) [2]. Bei anderen Ryzen-Prozessoren ist es ein Richtwert (Ryzen 9000 ist zum Beispiel für DDR5-5600 angegeben [3]). Das obere Ende ist eine typische 1:1-Grenze aus Tests. Liegt die Geschwindigkeit unter dem Bereich und ist die Nenngeschwindigkeit des Kits unbekannt, lautet das Ergebnis „Unbekannt“, denn ein langsames Kit und ein ausgeschaltetes Speicherprofil sehen gleich aus. Bei vier DDR5-Modulen raten wir nicht zum Aufrüsten, weil AMD dafür eine niedrigere Geschwindigkeit angibt. Das tatsächliche Verhältnis von FCLK oder UCLK kann Windows nicht auslesen. Das hier ist also eine Empfehlung und keine Messung.

## So behebst du es
::: variant aboveSync
::: include recoveryKey 5 6
::: include openBios
::: if am4
1. Prüfe im BIOS, ob **FCLK** auf der Hälfte der Speichergeschwindigkeit steht (bei DDR4-4000: 2000 MHz). Läuft das System so nicht stabil, kann eine niedrigere Speichergeschwindigkeit mit 1:1 die bessere Wahl sein.
:::
::: if am5
1. Suche im BIOS nach **UCLK DIV1 MODE** (Bezeichnung kann abweichen) und stelle **UCLK = MEMCLK** ein. Läuft das System so nicht stabil, kann eine niedrigere Speichergeschwindigkeit mit 1:1 die bessere Wahl sein.
:::

::: include noStart 7 8
:::
::: variant slowKit
1. Wenn du aufrüstest, passt zu dieser Plattform ein Kit im Bereich {{low}} bis {{high}} MT/s mit niedrigen CL-Timings. Takte über AMDs Spezifikation laufen nur mit dem EXPO- oder XMP-Profil des Kits [4]. Nutze zwei Module in den Steckplätzen, die das Handbuch empfiehlt.
:::
::: variant default
Nichts zu tun.
:::

## So prüfst du die Behebung
Starte den Scan erneut. Für das Taktverhältnis zeigen Tools wie ZenTimings oder das BIOS FCLK, UCLK und MCLK.

## Quellen
1. https://www.amd.com/de/products/processors/desktops/ryzen/5000-series/amd-ryzen-7-5800x3d.html
2. https://www.amd.com/de/products/processors/desktops/ryzen/7000-series/amd-ryzen-7-7800x3d.html
3. https://www.amd.com/de/products/processors/desktops/ryzen/9000-series/amd-ryzen-7-9800x3d.html
4. https://www.amd.com/de/products/processors/technologies/expo.html
5. https://learn.microsoft.com/de-de/windows/security/operating-system-security/data-protection/bitlocker/recovery-overview
6. https://support.microsoft.com/de-de/windows/security/encryption/find-your-bitlocker-recovery-key
7. https://www.asus.com/support/faq/1014276/
8. https://www.asus.com/support/faq/1040820/
