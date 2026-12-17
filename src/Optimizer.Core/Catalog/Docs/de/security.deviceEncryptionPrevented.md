# Keine automatische Geräteverschlüsselung

## Zusammenfassung
Verhindert, dass Windows die BitLocker-Geräteverschlüsselung von selbst einschaltet. Ein bereits verschlüsseltes Laufwerk wird nicht entschlüsselt.

## So funktioniert es
Auf geeigneten PCs schaltet die Geräteverschlüsselung nach der Einrichtung automatisch BitLocker ein. Seit Windows 11 24H2 sind mehr PCs geeignet [1]. Um das zu verhindern, nennt Microsoft PreventDeviceEncryption = 1 unter HKLM\SYSTEM\CurrentControlSet\Control\BitLocker [1].

## Warum es helfen kann
Sinnvoll vor einer Neuinstallation oder einem Laufwerkswechsel, wenn du kein verschlüsseltes Laufwerk willst, dessen Wiederherstellungsschlüssel du eventuell nicht hast.

## Belege
Microsoft beschreibt den Wert [1]. Ist die Verschlüsselung auf einem PC schon an, ändert sich nichts. Ob das der Fall ist, siehst du unter Einstellungen > Datenschutz und Sicherheit > Geräteverschlüsselung.

## Nachteile & Risiken
Ein unverschlüsseltes Laufwerk kann jeder lesen, der es aus dem PC nimmt. Um später zu verschlüsseln, mach die Änderung rückgängig und schalte Geräteverschlüsselung oder BitLocker ein.

Laut Microsofts BitLocker-Leitfaden für PC-Hersteller dürfen Hersteller die Geräteverschlüsselung nur ausschalten, wenn sie stattdessen eine eigene Verschlüsselung mitliefern. Sonst verstößt das gegen die Lizenzanforderungen von Windows 11 [2]. Der Leitfaden richtet sich an PC-Hersteller und sagt nicht, wie das für einen PC gilt, den du selbst einrichtest. Auf PCs mit Recall rät er außerdem von dem Wert ab [2].

## Wann du es nicht nutzen solltest
Auf einem Notebook, das das Haus verlässt, oder wenn auf dem Laufwerk Daten liegen, die privat bleiben müssen.

## Quellen
1. https://learn.microsoft.com/en-us/windows/security/operating-system-security/data-protection/bitlocker/
2. https://learn.microsoft.com/en-us/windows-hardware/design/device-experiences/oem-bitlocker
