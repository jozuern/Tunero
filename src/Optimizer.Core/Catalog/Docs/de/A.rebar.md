# Resizable BAR

## Zusammenfassung
::: variant off
::: status Problem
{{gpu}} unterstützt Resizable BAR, es ist aber aus. Schalte im BIOS „Above 4G Decoding“ und „Resizable BAR“ ein.
:::
:::
::: variant laptop
Resizable BAR ist für {{gpu}} aus. Bei Laptops hängt die Unterstützung vom Modell ab und kommt mit der Firmware des Herstellers. Eine Einstellung dafür gibt es nicht.
:::
::: variant active
::: status Ok
Resizable BAR ist für {{gpu}} aktiv: Der Prozessor kann auf den gesamten Grafikspeicher auf einmal zugreifen.
:::
:::
::: variant unsupported
::: status Unsupported
{{gpu}} unterstützt Resizable BAR nicht. Hier gibt es nichts zu ändern, denn keine BIOS-Einstellung kann es nachrüsten.
:::
:::
::: variant platform
Resizable BAR ist für {{gpu}} aus. Der Prozessor ist älter als die Plattformen, die NVIDIA und AMD dafür nennen (Intel Core 10. Generation, Ryzen 3000), oder unbekannt.
:::
::: variant unknownGpu
::: status Unknown
Wir kennen {{gpu}} noch nicht und können deshalb nicht sagen, ob sie Resizable BAR unterstützt. Das steht im Datenblatt des Herstellers.
:::
:::
::: variant unknownState
::: status Unknown
{{gpu}} unterstützt Resizable BAR, aber Windows verrät uns nicht, ob es an ist. Die NVIDIA-Systemsteuerung zeigt es unter Systeminformationen, falls sie installiert ist.
:::
:::
::: variant default
Wir konnten nicht prüfen, ob Resizable BAR an ist.
:::

## Warum das wichtig ist
Ohne Resizable BAR sieht der Prozessor den Grafikspeicher nur durch ein Fenster, das meist 256 MB groß ist [3]. Mit Resizable BAR vergrößert Windows dieses Fenster beim Start auf den gesamten Grafikspeicher [3]. NVIDIA schaltet es nur in Spielen ein, in denen die eigenen Tests einen Gewinn zeigen, von wenigen Prozent bis 12 %. Manche Spiele laufen damit langsamer [1]. Laut Intel brauchen Arc-Karten es für ein gutes Spielerlebnis: Ohne Resizable BAR werden Ausreißer bei den Frametimes größer, die Karten funktionieren aber trotzdem [4][5]. Der gemessene Gewinn unterscheidet sich je nach Hersteller. Eine Intel Arc A770 erreichte im Test von TechPowerUp ohne Resizable BAR nur 77 % ihrer Leistung in 1080p und 76 % in 1440p [11]. Bei AMD hat Club386 in fünf aktuellen Spielen 1 bis 17,5 % mehr gemessen (am meisten in Atomic Heart), in fünf älteren aber zwischen 4 % weniger und 3,5 % mehr [12]. Mit einer NVIDIA RTX 3080 maß TechSpot keinen Gewinn in 1080p und über alle Spiele 1 bis 2 % in 1440p und 4K [13]. Voraussetzung sind eine neuere Grafikkarte (NVIDIA ab RTX 30 [1], AMD Radeon ab RX 5000 [7], Intel Arc), UEFI-Start und eine BIOS-Einstellung [6]. Für Smart Access Memory nennt AMD einen Ryzen ab Serie 3000 auf einem Mainboard ab der 500er-Serie [7].
::: variant unsupported
Ältere Karten wie die GeForce-RTX-20-Serie unterstützen es nicht. Die Einstellung hätte also keine Wirkung.
:::
::: variant laptop
Bei Laptops hängt die Unterstützung für Resizable BAR vom Modell ab. Nur der Hersteller kann sie per Firmware-Update nachrüsten [1][2].
:::
::: variant platform
NVIDIA führt Intel-Core-Prozessoren der 10. und 11. Generation mit ihren Chipsätzen als unterstützt [1], AMD nennt Ryzen 3000 und neuer [7]. Manche Mainboard-Hersteller haben es mit inoffiziellen BIOS-Updates für ältere Plattformen nachgerüstet. NVIDIA weist darauf hin, dass die Ergebnisse dort schwanken können [1].
:::

## Wie wir es erkennen
Wir lesen die Größe der Speicherfenster der Grafikkarte (PCI-Speicherressourcen) über den Windows-Konfigurationsmanager aus. Ein Fenster größer als 256 MB heißt: Resizable BAR ist aktiv. Ob die Karte es unterstützt, steht in der GPU-Tabelle des Katalogs. Außerdem prüfen wir, ob der PC per UEFI startet und welchen Partitionsstil das Systemlaufwerk hat.

## So behebst du es
::: variant off
::: include recoveryKey 9 10
::: if mbr
1. **Sichere jetzt deine Dateien:** Der nächste Befehl ändert die Aufteilung des Systemlaufwerks. Es nutzt MBR, und wenn du CSM (Legacy-Start) abschaltest, startet Windows nicht mehr. Prüfe das Laufwerk in einer Eingabeaufforderung, die du als Administrator öffnest, mit `mbr2gpt /validate /allowFullOS`, wandle es mit `mbr2gpt /convert /allowFullOS` um und stelle die Firmware danach auf UEFI. Ist das Laufwerk verschlüsselt, muss der Schutz dafür angehalten sein [8].
:::
::: if cardUpdate
1. Deine Grafikkarte braucht eventuell zuerst ein Update ihrer eigenen Firmware (VBIOS) [1]. Das findest du auf NVIDIAs Seite zum Update-Tool und beim Kartenhersteller [2].
:::
::: include openBios
::: if menuPath
1. Auf deinem {{board}}: **{{menuPath}}**.
::: if menuUnverified
   Dieser Pfad ist noch nicht mit dem Handbuch deines Mainboards abgeglichen. Menünamen unterscheiden sich je nach Board und BIOS-Version. Passt der Pfad nicht, suche die Einstellung über ihren Namen.
:::
:::
::: ifnot menuPath
1. Schalte **Above 4G Decoding** und **Re-Size BAR Support** ein. Manche Mainboards nennen es Smart Access Memory oder Clever Access Memory (ASRock: C.A.M.) [6].
:::
1. Nur wenn das BIOS keine solche Einstellung hat: Aktualisiere es auf eine Version mit Resizable-BAR-Unterstützung und sieh noch einmal nach. Bietet der Mainboard-Hersteller keine an, unterstützt die Plattform es nicht.
::: include supportPage
1. Stelle sicher, dass **CSM** aus ist (reiner UEFI-Start) und das Windows-Laufwerk GPT nutzt [2][6].
1. Aktualisiere den Grafiktreiber.

::: include noStart 14 15
:::
::: variant platform
Suche auf der Supportseite deines Mainboard-Herstellers nach einer BIOS-Version, die Resizable BAR (oder Above 4G Decoding und Re-Size BAR) für deinen Prozessor nennt. Gibt es keine, kann die Plattform es nicht nutzen. Sonst musst du nichts ändern.
::: if supportUrl

Supportseite: {{supportUrl}}
:::
:::
::: variant laptop,active,unsupported,unknownGpu,unknownState
Nichts zu tun.
:::

## So prüfst du die Behebung
Starte den Scan erneut. Das größte Speicherfenster sollte der Größe des Grafikspeichers entsprechen. Auch die NVIDIA-Systemsteuerung zeigt unter Systeminformationen „Resizable BAR“ mit „Ja“ an [2].

## Quellen
1. https://www.nvidia.com/en-us/geforce/news/geforce-rtx-30-series-resizable-bar-support/
2. https://nvidia.custhelp.com/app/answers/detail/a_id/5165/~/nvidia-resizable-bar-firmware-update-tool
3. https://learn.microsoft.com/de-de/windows-hardware/drivers/display/resizable-bar-support
4. https://game.intel.com/stories/intel-arc-graphics-resizable-bar/
5. https://www.intel.com/content/www/us/en/support/articles/000092416/graphics.html
6. https://www.intel.com/content/www/us/en/support/articles/000090831/graphics.html
7. https://www.amd.com/en/legal/claims/gaming-details.html
8. https://learn.microsoft.com/de-de/windows/deployment/mbr-to-gpt
9. https://learn.microsoft.com/de-de/windows/security/operating-system-security/data-protection/bitlocker/recovery-overview
10. https://support.microsoft.com/de-de/windows/security/encryption/find-your-bitlocker-recovery-key
11. https://thinkcomputers.org/intel-arc-a7-gpus-become-useless-without-resizable-bar/
12. https://www.club386.com/?p=145731
13. https://www.techspot.com/review/2234-nvidia-resizable-bar/
14. https://www.asus.com/support/faq/1014276/
15. https://www.asus.com/support/faq/1040820/
