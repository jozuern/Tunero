::: if biosRestart
1. Open the BIOS: **Restart into the BIOS** on the **Fix a problem** page takes you there.
::: if biosKey
   Pressing **{{biosKey}}** during the start opens it too.
:::
:::
::: ifnot biosRestart
::: if biosKey
1. Open the BIOS: restart the PC and press **{{biosKey}}** as soon as it turns on.
:::
::: ifnot biosKey
1. Open the BIOS: restart the PC and press the key that the start screen or the manual names, often **Del** or **F2**.
:::
:::
