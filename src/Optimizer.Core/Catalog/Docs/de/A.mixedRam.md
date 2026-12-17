# RAM-Module aus verschiedenen Kits

## Zusammenfassung
::: status Info
Die Speichermodule haben unterschiedliche Teilenummern oder Größen und bilden damit kein Kit. Gemischte Module laufen womöglich nicht stabil mit ihrem XMP- oder EXPO-Takt.
:::
::: status Ok,Unknown,Unsupported,Problem
Prüft, ob alle Speichermodule dasselbe Modell und dieselbe Größe haben, wie in einem zusammengehörigen Kit.
:::

## Warum das wichtig ist
Ein Speicherkit ist nur mit genau seinen eigenen Modulen für den Nenntakt getestet. Wer Kits mischt, auch bei gleichem Takt, riskiert Instabilität, ein XMP- oder EXPO-Profil, das sich nicht einschalten lässt, oder einen PC, der nicht startet [1]. Mainboard-Hersteller empfehlen für zwei oder vier Module ein zusammengehöriges Set [2]. Instabiler Speicher zeigt sich durch Abstürze und Fehler, und Speicher, der unter seinem Profil laufen muss, kostet FPS.

## Wie wir es erkennen
Wir lesen Teilenummer und Größe jedes Moduls aus Windows aus (`Win32_PhysicalMemory`). Unterschiedliche Teilenummern oder Größen deuten auf verschiedene Kits hin. Zwei Kits desselben Modells sehen hier gleich aus, der Check erkennt sie also nicht.

## So behebst du es
1. Läuft der PC stabil und der Speicher mit seinem Nenntakt (siehe den Check zum Speichertakt), musst du nichts ändern.
2. **BitLocker:** Prüfe, bevor du BIOS-Einstellungen änderst, ob BitLocker oder die Geräteverschlüsselung aktiv ist. Wenn ja, setze den Schutz vorher aus (Start > **BitLocker verwalten** > **Schutz anhalten**) oder halte den Wiederherstellungsschlüssel bereit. Oft liegt er in deinem Microsoft-Konto. Nach einem BIOS-Update oder einer Änderung am TPM oder an der Startkonfiguration kann Windows beim nächsten Start danach fragen [3][4].
3. Stürzt der PC ab oder hält das XMP- oder EXPO-Profil nicht, teste zuerst ohne Profil und erhöhe den Takt dann schrittweise.
4. Dauerhaft hilft ein einzelnes Kit mit der Gesamtgröße, die du brauchst, am besten aus der Speicherliste des Mainboards (QVL) [2].

## So prüfst du die Behebung
Starte den Scan erneut. Alle Module sollten dieselbe Teilenummer und Größe zeigen.

## Quellen
1. https://www.corsair.com/us/en/explorer/diy-builder/memory/can-i-mix-corsair-memory-kits/
2. https://www.asus.com/support/faq/1042256/
3. https://learn.microsoft.com/de-de/windows/security/operating-system-security/data-protection/bitlocker/recovery-overview
4. https://learn.microsoft.com/de-de/windows/security/operating-system-security/data-protection/bitlocker/operations-guide
