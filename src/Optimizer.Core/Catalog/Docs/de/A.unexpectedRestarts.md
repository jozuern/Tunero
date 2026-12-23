# Unerwartete Abschaltungen

## Zusammenfassung
::: variant stop
Unerwartete Abschaltungen in den letzten 30 Tagen: {{count}}. Mindestens eine folgte auf einen Stop-Fehler ({{stopCode}}), Windows ist also abgestürzt.
:::
::: variant power
Unerwartete Abschaltungen in den letzten 30 Tagen: {{count}}. Kein Stop-Fehler protokolliert, also Stromausfall, Hänger oder erzwungenes Ausschalten.
:::
::: variant once
::: if powerButton
Der PC wurde in den letzten 30 Tagen einmal durch langes Drücken des Netzschalters ausgeschaltet. Warst du das, musst du nichts tun.
:::
::: ifnot powerButton
Der PC ging in den letzten 30 Tagen einmal aus, ohne herunterzufahren, etwa bei einem Stromausfall. Windows hat keinen Fehler notiert. Passiert es nicht noch einmal, musst du nichts tun.
:::
:::
::: variant default
::: status Ok
In den letzten 30 Tagen hat sich der PC nicht unerwartet abgeschaltet.
:::
::: status Unknown,Info,Unsupported,Problem
Wir konnten das System-Ereignisprotokoll nicht lesen und wissen deshalb nicht, ob sich der PC unerwartet abgeschaltet hat. Scanne noch einmal.
:::
:::

## Warum das wichtig ist
Schaltet sich der PC unerwartet ab, protokolliert Windows beim nächsten Start das Ereignis 41. Die Ursache ist eine unterbrochene Stromversorgung oder ein Stop-Fehler (Bluescreen) [1]. Gibt es keinen Stop-Fehlercode, nennt Microsoft als Prüfpunkte das Netzteil, einen Hänger, den du mit dem Netzschalter beendet hast, Übertaktung, den RAM und Überhitzung [1].
::: variant once
Eine einzelne Abschaltung beweist keinen Defekt: Ein Stromausfall, ein gezogener Stecker oder beim Laptop ein leerer Akku reicht [1]. Was du nicht gespeichert hattest, ist trotzdem weg. Passiert es wieder, lohnt sich ein genauerer Blick.
:::
::: variant stop,power,default
Jede unerwartete Abschaltung kostet ungespeicherte Arbeit und kann Dateien beschädigen [1].
:::

## Wie wir es erkennen
Wir lesen die Kernel-Power-Ereignisse mit der ID 41 der letzten 30 Tage aus dem System-Protokoll. Enthält das Ereignis einen Stop-Fehlercode (`BugcheckCode`), ist Windows abgestürzt. Ist `PowerButtonTimestamp` gesetzt, wurde der PC durch langes Drücken des Netzschalters ausgeschaltet [1].
::: if powerButton
Mindestens eine dieser Abschaltungen kam vom Netzschalter.
:::

## So behebst du es
::: variant stop
1. Schlage den Stop-Fehlercode {{stopCode}} in Microsofts Referenz der Fehlerprüfcodes nach [2]. Dort siehst du, auf welchen Teil des Systems er hinweist.
::: include recoveryKey 3 4
1. Aktualisiere Grafik-, Chipsatz- und Netzwerktreiber sowie das BIOS.
1. Schalte Übertaktung und Speicherprofile (XMP oder EXPO) testweise ab. Hören die Abstürze auf, waren diese Einstellungen nicht stabil [1].
:::
::: variant power
1. Ist der Strom ausgefallen oder hast du den PC absichtlich mit dem Netzschalter ausgeschaltet, gibt es nichts zu beheben.
1. Prüfe sonst, ob das Netzteil genug Leistung für die eingebauten Teile hat [1].
::: include recoveryKey 3 4
1. Schalte Übertaktung und Speicherprofile (XMP oder EXPO) testweise ab und prüfe die Temperaturen unter Last (Throttling-Test auf der Seite Zustand) [1].
:::
::: variant once
1. Überleg kurz: Gab es einen Stromausfall, wurde der Stecker gezogen oder hast du den Netzschalter gedrückt gehalten, weil der PC hing? Dann gibt es nichts zu beheben.
1. Weißt du den Grund nicht, warte ab. Passiert es innerhalb von 30 Tagen noch einmal, wird aus diesem Hinweis ein Problem, und du siehst, was du prüfen kannst.
:::
::: variant default
Nichts zu tun.
:::

## So prüfst du die Behebung
Starte den Scan nach ein paar Tagen normaler Nutzung erneut. Es sollten keine neuen unerwarteten Abschaltungen aufgelistet sein.

## Quellen
1. https://learn.microsoft.com/en-us/troubleshoot/windows-client/performance/event-id-41-restart
2. https://learn.microsoft.com/en-us/windows-hardware/drivers/debugger/bug-check-code-reference2
3. https://learn.microsoft.com/de-de/windows/security/operating-system-security/data-protection/bitlocker/recovery-overview
4. https://support.microsoft.com/de-de/windows/security/encryption/find-your-bitlocker-recovery-key
