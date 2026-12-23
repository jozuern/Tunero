::: if encrypted
1. **Check your recovery key first.** Your Windows drive is encrypted. After a BIOS update, a change in the BIOS or a change of the boot drive, Windows can ask for a 48-digit key at the next start [$1]. Open **aka.ms/myrecoverykey** on your phone, sign in and check that the key for this PC is listed [$2].
::: if bitLockerPage
   To be safe, you can also pause the protection: Start > **Manage BitLocker** > **Suspend protection**. It comes back by itself after the restart [$1].
:::
:::
::: if encryptionUnknown
1. **Recovery key:** if your Windows drive is encrypted (BitLocker or device encryption), Windows can ask for a 48-digit key at the next start after a BIOS update, a change in the BIOS or a change of the boot drive [$1]. Check first that you have it: **aka.ms/myrecoverykey** lists the keys saved in your Microsoft account [$2].
::: if bitLockerPage
   You can also pause the protection: Start > **Manage BitLocker** > **Suspend protection**. It comes back by itself after the restart [$1].
:::
:::
