# AMD-fTPM-Ruckler (AM4)
::: status Ok,Unknown,Unsupported
# AMD-Firmware-TPM (AM4)
:::

## Zusammenfassung
::: status Problem
Dieser AM4-Desktop nutzt AMDs Firmware-TPM, doch sein BIOS ist älter als AMDs Fix gegen kurze Systemhänger (AGESA 1.2.0.7). Aktualisiere das BIOS.
:::
::: status Ok
Das BIOS enthält AMDs Korrektur gegen Hänger durch das Firmware-TPM.
:::
::: status Unknown,Info,Unsupported
Wir konnten nicht lesen, wie alt das BIOS ist. BIOS-Versionen ab etwa Mai 2022 beheben kurze Hänger des ganzen Systems. Such auf der Supportseite des Mainboards nach einer neueren.
:::

## Warum das wichtig ist
AMD hat festgestellt, dass das Firmware-TPM (fTPM) auf bestimmten Ryzen-Systemen manchmal lange auf den Flash-Chip des Mainboards zugreift. Währenddessen reagiert das ganze System kurz nicht mehr [1]. AMDs Fix steckt in BIOS-Versionen auf Basis von AGESA 1.2.0.7 oder neuer, je nach Mainboard-Hersteller ab Anfang Mai 2022 [1]. Windows 11 verlangt TPM 2.0 [2], deshalb ist das fTPM auf AM4-PCs mit Windows 11 meist eingeschaltet.

## Wie wir es erkennen
Wir prüfen, ob der PC ein Desktop mit AM4-Ryzen ist und ob das aktive TPM von AMD kommt (Firmware-TPM). Laptops und Mini-PCs mit mobilen Ryzen-Prozessoren prüfen wir nicht, denn AMDs AGESA-Version gilt für die Desktop-Plattform AM4.
::: variant agesa
Die AGESA-Version lesen wir aus den Informationstabellen des BIOS.
:::
::: variant date
Das BIOS meldet für Desktop-AM4 keine AGESA-Version, deshalb gehen wir nach seinem Datum: Versionen ab Mai 2022 enthalten den Fix normalerweise.
:::

## So behebst du es
1. Lade das neueste BIOS für dein {{board}} von der Supportseite des Herstellers und achte in den Versionshinweisen auf AGESA 1.2.0.7 oder neuer [1].
::: if supportUrl
   Supportseite: {{supportUrl}}
:::
::: include recoveryKey 3 4
::: include flash
1. Nach dem Update sind die BIOS-Einstellungen oft zurückgesetzt. Schalte fTPM, das Speicherprofil (XMP oder DOCP) und Secure Boot bei Bedarf wieder ein.
1. Gibt es für dein Mainboard kein korrigiertes BIOS, empfiehlt AMD als Ausweg ein separates TPM-Modul (dTPM). Prüfe, ob dein Mainboard eines unterstützt, und schalte BitLocker oder die Geräteverschlüsselung vor dem Wechsel aus oder sichere deine Daten [1].

::: include noStart 5 6

## So prüfst du die Behebung
Starte den Scan erneut. AGESA-Version oder BIOS-Datum sollten neuer sein.

## Quellen
1. https://www.amd.com/en/resources/support-articles/faqs/PA-410.html
2. https://support.microsoft.com/de-de/windows/windows-11-system-requirements-86c11283-ea52-4782-9efd-7674389a7ba3
3. https://learn.microsoft.com/de-de/windows/security/operating-system-security/data-protection/bitlocker/recovery-overview
4. https://support.microsoft.com/de-de/windows/security/encryption/find-your-bitlocker-recovery-key
5. https://www.asus.com/support/faq/1014276/
6. https://www.asus.com/support/faq/1040820/
