# PCIe-Anbindung der Grafikkarte

## Zusammenfassung
::: variant slotLimited
::: status Problem,Info
{{gpu}} läuft mit weniger PCIe-Lanes, als sie unterstützt, weil der Steckplatz weniger bietet. Meist steckt sie im falschen Slot oder teilt sich Lanes mit anderen Geräten.
:::
:::
::: variant trainedDown
::: status Problem,Info
{{gpu}} läuft mit weniger PCIe-Lanes, als sie unterstützt. Typische Ursachen sind der Steckplatz, ein Riser-Kabel, eine nicht ganz eingerastete Karte oder geteilte Lanes.
:::
:::
::: variant designLimited
{{gpu}} läuft mit weniger PCIe-Lanes als ihr Maximum. In Laptops kann der Grafikchip konstruktionsbedingt mit weniger Lanes angebunden sein.
:::
::: variant fullBandwidth
::: status Ok
{{gpu}} läuft mit {{lanes}} PCIe-Lanes. Bei PCIe {{gen}}.0 ist das so schnell wie 16 Lanes bei PCIe 4.0. In einem Test kostete es etwa 1 %, du musst also nichts tun.
:::
:::
::: variant underLoad
::: status Problem,Info
{{gpu}} hat unter Last nur PCIe {{loadGen}}.0 erreicht, obwohl Karte und Steckplatz PCIe {{gen}}.0 können. Ein Riser-Kabel, eine schlecht sitzende Karte oder das BIOS kann der Grund sein.
:::
:::
::: variant default
::: status Ok
{{gpu}} nutzt alle PCIe-Lanes, die sie unterstützt.
:::
::: status Unknown,Info,Unsupported
Windows meldet die PCIe-Anbindung dieser Grafikkarte nicht. Das kostenlose Tool GPU-Z zeigt sie als Busanbindung.
:::
:::

## Warum das wichtig ist
Die Grafikkarte tauscht Daten über PCIe-Lanes mit dem Prozessor aus. Eine x16-Karte, die mit x8 oder x4 läuft, hat nur die Hälfte oder ein Viertel der Bandbreite, und jede ältere PCIe-Generation halbiert sie noch einmal. TechPowerUp hat gemessen, was das eine GeForce RTX 5090 kostet: etwa 1 % mit PCIe 5.0 x8, etwa 4 % in 1080p und 1440p mit PCIe 3.0 x16 und 6 bis 11 % mit PCIe 4.0 x4 [2]. Eine langsamere Karte verliert weniger, es sei denn, ein Spiel braucht mehr Grafikspeicher, als sie hat. Karten, die von Haus aus mit weniger Lanes gebaut sind, zum Beispiel x8, vergleichen wir mit ihrem eigenen Maximum und melden sie deshalb nicht.
::: variant designLimited
In einem Laptop legt der Hersteller die Lanes fest. Du kannst hier also nichts ändern.
:::
::: variant fullBandwidth
Manche Mainboards geben der Grafikkarte nur 8 Lanes, wenn in einem bestimmten M.2-Steckplatz eine schnelle SSD steckt. Mit PCIe 5.0 macht das kaum etwas aus [2].
:::
::: variant underLoad
Eine Karte mit nur 8 Lanes spürt eine ältere Generation am stärksten, weil sie keine Lanes übrig hat.
:::

## Wie wir es erkennen
Wir lesen aus Windows die aktuelle (ausgehandelte) und die maximale PCIe-Breite der Grafikkarte aus, dazu das Maximum des Steckplatzes (Ports) darüber. Die Breite ist die Anzahl der Lanes, die die Verbindung nutzt [1]. Manche Karten (AMD Radeon ab RX 5000) enthalten einen PCIe-Switch, den wir überspringen, um die Verbindung zwischen Karte und Steckplatz zu erreichen. Lanes und Generation bewerten wir zusammen. Die Generation sinkt im Leerlauf, um Strom zu sparen, deshalb nimmt der Scan die höchste, die Karte und Steckplatz beide können. Weniger Lanes, die noch so viel schaffen wie PCIe 4.0 x16, gelten als in Ordnung, bis zur Hälfte davon als Hinweis und ein Viertel oder weniger (PCIe 3.0 x8, PCIe 4.0 x4) als Problem. Viele Mainboards melden das Maximum des Steckplatzes nicht. Dann gilt die Verbindung nur als in Ordnung, wenn sie beim Scan oder im Throttling-Test so schnell lief, sonst bekommst du einen Hinweis statt eines Problems.

Die Generation unter Last kommt aus dem Throttling-Test auf der Seite Leistung in Tunero, der den NVIDIA-Treiber einmal pro Sekunde fragt [3]. Wir nehmen den höchsten Wert, während die Karte mehr als halb ausgelastet war und in einem ihrer schnellen Leistungszustände (P0 bis P2) lief, und nur aus einem Test der letzten 30 Tage.

## So behebst du es
::: variant slotLimited
1. Sieh im Handbuch des Mainboards nach, welcher Steckplatz mit 16 Lanes direkt an der CPU hängt. Meist ist das der oberste lange Slot.
2. Setze die Karte dort ein.
3. Prüfe im Handbuch auch, ob Lanes geteilt werden. Bei manchen Mainboards halbiert die Nutzung bestimmter M.2-Steckplätze den Grafikkarten-Slot auf x8.
:::
::: variant trainedDown
1. Fahre den PC herunter, zieh den Netzstecker und setze die Karte fest neu ein. Die Verriegelung am Slot muss einrasten.
2. Nutzt du ein Riser-Kabel (vertikaler Einbau), teste die Karte ohne Riser oder mit einem, der zur PCIe-Generation passt.
3. Prüfe im Handbuch, ob Lanes geteilt werden. Manche M.2-Steckplätze nehmen dem Grafikkarten-Slot Lanes weg.
:::
::: variant underLoad
::: include recoveryKey 4 5
::: include openBios
1. Suche im BIOS nach der PCIe-Geschwindigkeit des Grafikkarten-Steckplatzes (**PCIe Speed**, **PEG Link Speed** oder **PCIEX16 Link Speed**) und stelle sie auf **Auto**.
1. Nutzt du ein Riser-Kabel (vertikaler Einbau), teste ohne oder mit einem, das für die PCIe-Generation der Karte gemacht ist.
1. Fahre den PC herunter, zieh den Netzstecker und setze die Karte fest neu ein. Entferne vorher Staub aus dem Steckplatz.
1. Starte den Throttling-Test auf der Seite Leistung in Tunero erneut, während ein Spiel läuft.

::: include noStart 6 7
:::
::: variant designLimited,fullBandwidth,default
Nichts zu tun.
:::

## So prüfst du die Behebung
Starte den Scan erneut. Die aktuelle Breite sollte dem Maximum der Karte entsprechen. Die Generation unter Last ändert sich erst nach einem neuen Throttling-Test. Auch GPU-Z zeigt die Busanbindung (mit dem integrierten Lasttest siehst du die Generation unter Last).

## Quellen
1. https://learn.microsoft.com/de-de/windows-hardware/drivers/ddi/ntddk/ns-ntddk-_pci_express_link_status_register
2. https://www.techpowerup.com/review/nvidia-geforce-rtx-5090-pci-express-scaling/33.html
3. https://docs.nvidia.com/deploy/nvml-api/api/group__nvmlDeviceQueries.html
4. https://learn.microsoft.com/de-de/windows/security/operating-system-security/data-protection/bitlocker/recovery-overview
5. https://support.microsoft.com/de-de/windows/security/encryption/find-your-bitlocker-recovery-key
6. https://www.asus.com/support/faq/1014276/
7. https://www.asus.com/support/faq/1040820/
