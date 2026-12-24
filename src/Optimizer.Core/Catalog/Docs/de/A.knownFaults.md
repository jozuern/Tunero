# Bekannte Fehler in Treiber und BIOS

## Zusammenfassung
::: status Problem,Info
::: variant driver
Treiber {{version}}: {{short_de}} Behoben ab {{target}}.
:::
::: variant bios
BIOS {{version}}: {{short_de}} Behoben ab {{target}}.
:::
:::
::: status Ok
::: variant driver
Treiber {{version}} für {{part}} steht nicht auf unserer Liste der Versionen mit bekanntem Fehler.
:::
::: variant bios
BIOS {{version}} steht nicht auf unserer Liste der Versionen mit bekanntem Fehler.
:::
:::
::: status Unsupported
Wir wissen nicht, zu welcher AMD-Version der Treiber für {{part}} gehört, und können ihn deshalb nicht mit unserer Liste bekannter Fehler vergleichen.
:::
::: status Unknown
Wir konnten die Version deines Grafiktreibers nicht lesen und sie deshalb nicht mit unserer Liste bekannter Fehler vergleichen.
:::

## Warum das wichtig ist
Der neueste Treiber ist nicht immer der beste. Ab und zu bringt eine Version einen Fehler mit, der Tempo kostet, Spiele abstürzen lässt oder die SSD abnutzt, und der Hersteller behebt ihn ein paar Wochen später. NVIDIA hat zum Beispiel einen Treiber korrigiert, der ständig in eine Protokolldatei auf dem Systemlaufwerk schrieb [2], und AMD einen, der auf die SSD schrieb, während der PC nichts zu tun hatte [3]. ASUS fand 2025 bei einigen ROG-Notebooks Ruckler, die vom BIOS kamen [4]. Gegen so einen Fehler hilft keine Windows-Einstellung, nur eine andere Version.
::: status Problem,Info
Was über deine Version bekannt ist:

{{faults_de}}
::: if derived
Der Hersteller hat den Fehler bestätigt, sagt aber nicht genau, welche Versionen ihn haben oder welche ihn für deine Karte behebt. Das schließen wir aus der Reihenfolge der Versionen. Nimm es deshalb als Hinweis.
:::
:::

## Wie wir es erkennen
::: variant driver,default
Wir lesen die Treiberversion aus Windows [1] und vergleichen sie mit einer Liste von Fehlern, die NVIDIA oder AMD bestätigt und behoben hat. Bei AMD übersetzt die Liste die Nummer, die Windows zeigt, in die Version (zum Beispiel 26.10.2), soweit AMDs Versionshinweise sie nennen.
:::
::: variant bios
Wir lesen die BIOS-Version aus Windows und vergleichen sie mit einer Liste von Fehlern, die der Hersteller bestätigt und behoben hat.
:::
Die Liste kommt mit Tunero. Ein Fehler, der später bekannt wurde, fehlt bis zur nächsten Version. Fehler einzelner Spiele lassen wir weg.
::: if listDate
Zuletzt geprüft haben wir die Liste am {{listDate}}.
:::
::: status Problem,Info
Hier ist dieser Fehler beschrieben:

{{faultSources}}
:::

## So behebst du es
::: status Problem,Info
::: variant driver
1. Lade Version {{target}} oder eine neuere beim Hersteller herunter: {{download}}
2. Installiere sie und starte den PC neu.
::: if other
   Behoben wurde der Fehler schon in {{fixed}}. Wir nennen eine spätere Version, weil diese eine Beta war oder selbst einen Fehler hatte.
:::
::: if nvidia
3. Macht ein neuerer Treiber neue Probleme, geh zur letzten Version zurück, die lief: Entferne den NVIDIA-Grafiktreiber unter **Einstellungen > Apps > Installierte Apps** und installiere die ältere Version vom Hersteller. Von **Vorheriger Treiber** im Geräte-Manager rät NVIDIA ab, weil dabei nicht zuverlässig alle Dateien zurückkommen [2].
:::
::: ifnot nvidia
3. Macht ein neuerer Treiber neue Probleme, geh zur letzten Version zurück, die lief: Geräte-Manager > Grafikkarten > deine Karte > Treiber > **Vorheriger Treiber**.
:::

Bei einem Laptop bietet die Supportseite des Herstellers vielleicht den passenderen Treiber an.
:::
::: variant bios
::: include recoveryKey 5 6
1. Lade BIOS {{target}} oder ein neueres für genau dein Modell von der Supportseite des Herstellers herunter: {{download}}
1. Schließe das Netzteil an, starte das Update und schalte den PC nicht aus, solange es läuft.

::: include noStart 7 8
:::
:::
::: status Ok,Unknown,Unsupported
Nichts zu tun.
:::

## So prüfst du die Behebung
Starte den Scan erneut.
::: if target
Die Version sollte {{target}} oder neuer sein.
:::

## Quellen
1. https://learn.microsoft.com/en-us/windows/win32/cimwin32prov/win32-videocontroller
2. https://us.download.nvidia.com/Windows/621.40/621.40-geforce-win11-x64-release-notes.pdf
3. https://www.amd.com/en/resources/support-articles/release-notes/RN-RAD-WIN-26-11-1.html
4. https://www.tomshardware.com/laptops/asus-ships-beta-bios-to-fix-stuttering-rog-laptops
5. https://learn.microsoft.com/de-de/windows/security/operating-system-security/data-protection/bitlocker/recovery-overview
6. https://support.microsoft.com/de-de/windows/security/encryption/find-your-bitlocker-recovery-key
7. https://www.asus.com/support/faq/1014276/
8. https://www.asus.com/support/faq/1040820/
