::: if biosRestart
1. Öffne das BIOS: **Ins BIOS neu starten** auf der Seite **Problem lösen** bringt dich dorthin.
::: if biosKey
   Du kommst auch hinein, wenn du beim Start **{{biosKey}}** drückst.
:::
:::
::: ifnot biosRestart
::: if biosKey
1. Öffne das BIOS: Starte den PC neu und drücke **{{biosKey}}**, sobald er angeht.
:::
::: ifnot biosKey
1. Öffne das BIOS: Starte den PC neu und drücke die Taste, die der Startbildschirm oder das Handbuch nennt, oft **Entf** oder **F2**.
:::
:::
