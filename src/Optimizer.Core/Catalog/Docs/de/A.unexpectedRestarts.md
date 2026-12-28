# Unerwartete Abschaltungen

## Zusammenfassung
::: variant stop
::: status Problem
Unerwartete Abschaltungen in den letzten 30 Tagen: {{count}}. Mindestens eine folgte auf einen Stop-Fehler ({{stopCode}}), Windows ist also abgestürzt.
:::
:::
::: variant power
::: status Problem
Unerwartete Abschaltungen in den letzten 30 Tagen: {{count}}. Kein Stop-Fehler protokolliert, also Stromausfall, Hänger oder erzwungenes Ausschalten.
:::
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
Schaltet sich der PC unerwartet ab, protokolliert Windows beim nächsten Start das Ereignis 41. Die Ursache kann eine unterbrochene Stromversorgung oder ein Stop-Fehler (Bluescreen) sein [1]. Gibt es keinen Stop-Fehlercode, nennt Microsoft als Prüfpunkte das Netzteil, einen Hänger, den du mit dem Netzschalter beendet hast, Übertaktung, den RAM und Überhitzung [1].
::: variant once
Eine einzelne Abschaltung beweist keinen Defekt: Ein Stromausfall, ein gezogener Stecker oder beim Laptop ein leerer Akku reicht [1]. Was du nicht gespeichert hattest, ist trotzdem weg. Passiert es wieder, lohnt sich ein genauerer Blick.
:::
::: variant stop,power,default
Jede unerwartete Abschaltung kostet ungespeicherte Arbeit und kann Dateien beschädigen [1].
:::

## Wie wir es erkennen
Wir lesen die Kernel-Power-Ereignisse mit der ID 41 der letzten 30 Tage aus dem System-Protokoll und die Absturzberichte von Windows (Ereignis 1001). Enthält das Ereignis einen Stop-Fehlercode (`BugcheckCode`), ist Windows abgestürzt. Ist `PowerButtonTimestamp` gesetzt, wurde der PC durch langes Drücken des Netzschalters ausgeschaltet [1].
::: if powerButton
Mindestens eine dieser Abschaltungen kam vom Netzschalter.
:::
::: variant stop,power
Hat Tunero etwas geändert und liegt davor und danach mindestens eine Woche, zählen wir die Abschaltungen auf beiden Seiten. Die zeitliche Reihenfolge ist ein Hinweis, kein Beweis für die Ursache.
:::

## So behebst du es
::: variant stop
::: if meaning_de
Das sagen die Stop-Codes. Ein Code weist auf einen Teil des PCs hin, er beweist nicht, dass dieser Teil defekt ist:

{{meaning_de}}
:::
::: if mixed
Die Codes weisen auf verschiedene Teile hin. Instabiler RAM kann sich in vielen verschiedenen Codes zeigen, deshalb kommt er zuerst.
:::
::: if onlySinceChanges
1. In der Woche vor deinen letzten Änderungen mit Tunero ({{changesDay}}) hat sich der PC nicht unerwartet abgeschaltet, seitdem schon. Mach sie testweise auf der Seite **Änderungen** rückgängig und beobachte, ob es aufhört.
:::
::: if windowsUpdate
1. In der Woche, bevor es anfing, wurde ein Windows-Update installiert. Helfen die Schritte unten nicht, öffne Einstellungen > Windows Update > **Updateverlauf** > **Updates deinstallieren**. Microsoft rät, vorher deine Windows-Version neu zu installieren (Einstellungen > System > **Wiederherstellung**), und ein entferntes Update kann eine Sicherheitslücke offen lassen [5].
:::
::: if steps_de
{{steps_de}}
:::
::: ifnot meaning_de
1. Schlage den Stop-Fehlercode {{stopCode}} in Microsofts Referenz der Fehlerprüfcodes nach [2]. Dort siehst du, auf welchen Teil des Systems er hinweist.
1. Aktualisiere Grafik-, Chipsatz- und Netzwerktreiber.
:::
::: if bios
::: include recoveryKey 3 4
:::
::: if biosSteps_de
{{biosSteps_de}}
:::
::: ifnot meaning_de
1. Schalte Übertaktung und Speicherprofile (XMP oder EXPO) testweise ab. Hören die Abstürze auf, waren diese Einstellungen nicht stabil [1].
1. Sieh auf der Website des PC- oder Mainboard-Herstellers nach, ob es ein neueres BIOS gibt. Bricht das Update ab, startet der PC womöglich nicht mehr: Stürzt er oft ab, lass es in einer Werkstatt machen.
:::
:::
::: variant power
::: if laptop
1. War der Akku leer oder hast du den Laptop absichtlich mit dem Netzschalter ausgeschaltet, gibt es nichts zu beheben.
:::
::: ifnot laptop
1. Ist der Strom ausgefallen oder hast du den PC absichtlich mit dem Netzschalter ausgeschaltet, gibt es nichts zu beheben.
:::
::: if onlySinceChanges
1. In der Woche vor deinen letzten Änderungen mit Tunero ({{changesDay}}) hat sich der PC nicht unerwartet abgeschaltet, seitdem schon. Mach sie testweise auf der Seite **Änderungen** rückgängig und beobachte, ob es aufhört.
:::
::: if laptop
1. Sichere zuerst deine Fotos und Dokumente auf ein externes Laufwerk oder in die Cloud.
1. Passiert es, wenn der Laptop heiß ist? Halte die Lüftungsschlitze frei, stell ihn nicht auf Decken oder Kissen und lass den Staub aus dem Lüfter entfernen.
1. Passiert es nur im Akkubetrieb? Dann ist vielleicht der Akku verschlissen: Sieh unter **Dieser PC**, Laufwerke und Akku nach. Passiert es nur am Netzteil, probiere ein anderes aus, das zum Laptop passt.
1. Hört es nicht auf, bring den Laptop in eine Werkstatt und zeig dort die Liste auf der Seite **Dieser PC**.
:::
::: ifnot laptop
1. Sichere zuerst deine Fotos und Dokumente auf ein externes Laufwerk oder in die Cloud.
1. Prüfe, ob das Netzteil genug Leistung für die eingebauten Teile hat [1].
::: include recoveryKey 3 4
1. Schalte Übertaktung und Speicherprofile (XMP oder EXPO) testweise ab und prüfe die Temperaturen unter Last (Throttling-Test auf der Seite Messen in Tunero) [1].
1. Hört es nicht auf, bring den PC in eine Werkstatt und zeig dort die Liste auf der Seite **Dieser PC**.
:::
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
5. https://support.microsoft.com/en-us/windows/how-to-uninstall-a-windows-update-c77b8f9b-e4dc-4e9f-a803-fdec12e59fb0
