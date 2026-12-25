# RAM-Module aus verschiedenen Kits
::: status Ok,Unknown,Unsupported
# RAM-Module
:::

## Zusammenfassung
::: status Info
Die Speichermodule haben unterschiedliche Teilenummern oder Größen und bilden damit kein Kit. Gemischte Module laufen womöglich nicht stabil mit ihrem XMP- oder EXPO-Takt.
:::
::: status Ok
Alle RAM-Module sind vom selben Modell und gleich groß.
:::
::: status Unknown,Unsupported,Problem
Windows verrät uns nicht das Modell jedes RAM-Moduls, deshalb können wir sie nicht vergleichen. Läuft der PC stabil, musst du nichts tun.
:::

## Warum das wichtig ist
Ein Speicherkit ist nur mit genau seinen eigenen Modulen für den Nenntakt getestet. Wer Kits mischt, auch bei gleichem Takt, riskiert Instabilität, ein XMP- oder EXPO-Profil, das sich nicht einschalten lässt, oder einen PC, der nicht startet [1]. Mainboard-Hersteller empfehlen für zwei oder vier Module ein zusammengehöriges Set [2]. Instabiler Speicher zeigt sich durch Abstürze und Fehler, und Speicher, der unter seinem Profil laufen muss, kostet FPS.

## Wie wir es erkennen
Wir lesen Teilenummer und Größe jedes Moduls aus Windows aus (`Win32_PhysicalMemory`). Unterschiedliche Teilenummern oder Größen deuten auf verschiedene Kits hin. Zwei Kits desselben Modells sehen hier gleich aus, die Prüfung erkennt sie also nicht.

## So behebst du es
1. Läuft der PC stabil und der Speicher mit seinem Nenntakt (siehe die Prüfung zum Speichertakt), musst du nichts ändern.
::: include recoveryKey 3 4
1. Stürzt der PC ab oder hält das XMP- oder EXPO-Profil nicht, teste zuerst ohne Profil und erhöhe den Takt dann schrittweise.
1. Dauerhaft hilft ein einzelnes Kit mit der Gesamtgröße, die du brauchst, am besten aus der Speicherliste des Mainboards (QVL) [2].

::: include noStart 5 6

## So prüfst du die Behebung
Starte den Scan erneut. Alle Module sollten dieselbe Teilenummer und Größe zeigen.

## Quellen
1. https://www.corsair.com/us/en/explorer/diy-builder/memory/can-i-mix-corsair-memory-kits/
2. https://www.asus.com/support/faq/1042256/
3. https://learn.microsoft.com/de-de/windows/security/operating-system-security/data-protection/bitlocker/recovery-overview
4. https://support.microsoft.com/de-de/windows/security/encryption/find-your-bitlocker-recovery-key
5. https://www.asus.com/support/faq/1014276/
6. https://www.asus.com/support/faq/1040820/
