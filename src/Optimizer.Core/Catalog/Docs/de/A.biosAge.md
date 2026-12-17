# BIOS älter als ein Jahr

## Zusammenfassung
::: status Info
Das BIOS des {{board}} ist über ein Jahr alt. Schau nach, ob es eine neuere Version gibt. Updates beheben oft Stabilitäts- und Kompatibilitätsprobleme.
:::
::: status Ok,Unknown,Problem,Unsupported
Prüft das Alter des BIOS.
:::

## Warum das wichtig ist
BIOS-Updates bringen neuen CPU-Microcode sowie Fixes für Kompatibilität und Sicherheit. Intel und AMD verteilen zum Beispiel Fixes für die CPU-Stabilität und gegen Systemhänger über BIOS-Updates [1][2]. Manche Updates ergänzen Funktionen wie Smart Access Memory (Resizable BAR) [3]. Nicht jedes Update ist für Spiele wichtig. Und wenn der Hersteller für ein älteres Mainboard keine Updates mehr veröffentlicht, gibt es schlicht nichts Neueres. Deshalb ist das ein Hinweis und kein Problem.

## Wie wir es erkennen
Wir lesen Datum und Version des BIOS über Windows aus.

## So behebst du es
::: ifnot laptop
1. Öffne die Supportseite deines {{board}} und vergleiche die neueste BIOS-Version mit deiner.
::: if supportUrl
   Supportseite: {{supportUrl}}
:::
2. Lies die Versionshinweise. Aktualisiere, wenn sie etwas beheben, das dich betrifft, und nutze dafür die Methode aus dem Handbuch (oft ein USB-Stick und das Flash-Tool im BIOS).
3. **BitLocker:** Ist BitLocker oder die Geräteverschlüsselung aktiv, setze den Schutz vorher aus (Start > **BitLocker verwalten** > **Schutz anhalten**) oder halte den Wiederherstellungsschlüssel bereit. Oft liegt er in deinem Microsoft-Konto. Nach einem BIOS-Update oder einer Änderung am TPM oder an der Startkonfiguration kann Windows beim nächsten Start danach fragen [4][5].
4. Schalte den PC während des Updates nicht aus. Danach sind die BIOS-Einstellungen eventuell zurückgesetzt. Schalte XMP oder EXPO, Secure Boot und TPM bei Bedarf wieder ein.
:::
::: if laptop
1. BIOS-Updates für Laptops gibt es über die Support-App oder die Webseite des Herstellers, manchmal auch über Windows Update. Schließe vor dem Update das Netzteil an.
2. **BitLocker:** Ist BitLocker oder die Geräteverschlüsselung aktiv, setze den Schutz vorher aus (Start > **BitLocker verwalten** > **Schutz anhalten**) oder halte den Wiederherstellungsschlüssel bereit. Oft liegt er in deinem Microsoft-Konto. Nach einem BIOS-Update kann Windows beim nächsten Start danach fragen [4][5].
:::

## So prüfst du die Behebung
Starte den Scan erneut. Das BIOS-Datum sollte neuer sein.

## Quellen
1. https://www.intel.com/content/www/us/en/support/articles/000102331/processors.html
2. https://www.amd.com/en/resources/support-articles/faqs/PA-410.html
3. https://www.amd.com/en/legal/claims/gaming-details.html
4. https://learn.microsoft.com/de-de/windows/security/operating-system-security/data-protection/bitlocker/recovery-overview
5. https://learn.microsoft.com/de-de/windows/security/operating-system-security/data-protection/bitlocker/operations-guide
