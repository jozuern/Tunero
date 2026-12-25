# BIOS älter als ein Jahr
::: status Ok,Unknown,Unsupported
# Alter des BIOS
:::

## Zusammenfassung
::: variant old
::: status Ok
Das BIOS des {{board}} ist über ein Jahr alt. Das ist kein Fehler. Kennt Tunero eine wichtige Korrektur, die dir fehlt, hat sie einen eigenen Eintrag.
:::
:::
::: variant default
::: status Ok
Das BIOS des {{board}} ist höchstens ein Jahr alt.
:::
::: status Unknown,Info,Problem,Unsupported
Wir konnten nicht lesen, wie alt das BIOS ist.
:::
:::

## Warum das wichtig ist
Ein altes BIOS ist für sich genommen kein Fehler. Updates bringen neuen CPU-Microcode sowie Korrekturen für Kompatibilität und Sicherheit. Intel und AMD verteilen so zum Beispiel Korrekturen für die CPU-Stabilität und gegen Systemhänger [1][2]. Manche Updates ergänzen Funktionen wie Smart Access Memory (Resizable BAR) [3]. Ein Update lohnt sich, wenn der PC abstürzt, wenn du einen neuen Prozessor oder neuen RAM einbaust oder wenn die Versionshinweise etwas nennen, das dich betrifft. Veröffentlicht der Hersteller keine Updates mehr, gibt es nichts Neueres.

## Wie wir es erkennen
Wir lesen Datum und Version des BIOS über Windows aus.

## So behebst du es
::: variant old
::: status Ok,Info
Du musst nichts tun. Willst du aktualisieren:
:::

::: ifnot laptop
1. Öffne die Supportseite deines {{board}} und vergleiche die neueste BIOS-Version mit deiner.
::: if supportUrl
   Supportseite: {{supportUrl}}
:::
1. Lies die Versionshinweise. Aktualisiere, wenn sie etwas beheben, das dich betrifft.
::: include recoveryKey 4 5
::: include flash
1. Nach dem Update sind die BIOS-Einstellungen eventuell zurückgesetzt. Schalte XMP oder EXPO, Secure Boot und TPM bei Bedarf wieder ein.
:::
::: if laptop
1. BIOS-Updates für Laptops gibt es auf der Supportseite des Herstellers oder über sein Update-Programm, manchmal auch über Windows Update.
::: include supportPage
::: include recoveryKey 4 5
1. Schließe vor dem Update das Netzteil an und schalte den Laptop nicht aus, solange das Update läuft.
:::

::: include noStart 6 7
:::

## So prüfst du die Behebung
Starte den Scan erneut. Das BIOS-Datum sollte neuer sein.

## Quellen
1. https://www.intel.com/content/www/us/en/support/articles/000102331/processors.html
2. https://www.amd.com/en/resources/support-articles/faqs/PA-410.html
3. https://www.amd.com/en/legal/claims/gaming-details.html
4. https://learn.microsoft.com/de-de/windows/security/operating-system-security/data-protection/bitlocker/recovery-overview
5. https://support.microsoft.com/de-de/windows/security/encryption/find-your-bitlocker-recovery-key
6. https://www.asus.com/support/faq/1014276/
7. https://www.asus.com/support/faq/1040820/
