::: if encrypted
1. **Prüfe zuerst deinen Wiederherstellungsschlüssel.** Dein Windows-Laufwerk ist verschlüsselt. Nach einem BIOS-Update, einer Änderung im BIOS oder einem Wechsel des Startlaufwerks kann Windows beim nächsten Start nach einem 48-stelligen Schlüssel fragen [$1]. Öffne **aka.ms/myrecoverykey** am Handy, melde dich an und sieh nach, ob der Schlüssel für diesen PC dort steht [$2].
::: if bitLockerPage
   Zur Sicherheit kannst du den Schutz auch anhalten: Start > **BitLocker verwalten** > **Schutz anhalten**. Nach dem Neustart ist er von selbst wieder an [$1].
:::
:::
::: if encryptionUnknown
1. **Wiederherstellungsschlüssel:** Ist dein Windows-Laufwerk verschlüsselt (BitLocker oder Geräteverschlüsselung), kann Windows nach einem BIOS-Update, einer Änderung im BIOS oder einem Wechsel des Startlaufwerks beim nächsten Start nach einem 48-stelligen Schlüssel fragen [$1]. Prüfe vorher, ob du ihn hast: **aka.ms/myrecoverykey** listet die Schlüssel, die in deinem Microsoft-Konto liegen [$2].
::: if bitLockerPage
   Du kannst den Schutz auch anhalten: Start > **BitLocker verwalten** > **Schutz anhalten**. Nach dem Neustart ist er von selbst wieder an [$1].
:::
:::
