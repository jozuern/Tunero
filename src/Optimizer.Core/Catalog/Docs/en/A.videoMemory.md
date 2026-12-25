# Video memory

## Summary
::: variant slowLink
{{gpu}} has {{vram}} of video memory and a slow link to the PC. A game that needs more can stutter badly. Setting textures one step lower often helps.
:::
::: variant memory
{{gpu}} has {{vram}} of video memory, and the PC has {{memory}} of memory. A game that needs more of both can stutter. Setting textures one step lower often helps.
:::
::: variant enough
::: status Ok
{{gpu}} has {{vram}} of video memory, more than the 8 GB that current games fill first.
:::
:::
::: variant default
::: status Ok
{{gpu}} has {{vram}} of video memory. A fast link and enough memory soften it when a game needs more.
:::
::: status Unknown,Info,Unsupported
We could not read the video memory of your graphics card or how it is connected. Task Manager > Performance > GPU shows the memory.
:::
:::

## Why it matters
Textures and other data of a game lie in the video memory. When a game needs more than the card has, the rest goes over the PCIe link into the PC's memory, which is much slower. The average frame rate may still look fine while the slowest frames get far worse. Below the limit you notice nothing.

How much it costs depends on the way the data takes. TechSpot compared the 8 GB and the 16 GB version of the GeForce RTX 5060 Ti, a card with 8 lanes: in Spider-Man 2 the larger one was 120 % faster with PCIe 5.0, 210 % with PCIe 4.0 and 592 % with PCIe 3.0 [1]. The amount of memory counts as well: with an 8 GB Radeon RX 9060 XT, 32 GB instead of 16 GB raised the 1 % lows in the same game by more than 60 % [2]. These are games and settings that go beyond 8 GB, not the normal case.

## How we detected it
We read the video memory, the lanes and the PCIe generation of card and slot, and the installed memory from Windows. You get this note for a card with 8 GB or less when it runs with 8 lanes or fewer on PCIe 4.0 or older, or when the PC has 16 GB of memory or less. The current generation drops at idle, so the maximum of card and slot counts. We do not measure whether your games need more.

## How to fix
::: variant slowLink,memory
1. In the game, set **texture quality** one step lower. Many games show how much video memory the settings need. This costs a little detail and no money, and it often helps most.
2. If you use DLSS, FSR or XeSS, a lower quality level saves some video memory too.
3. Close programs that use video memory while you play, such as browsers and wallpaper programs. Task Manager > Details shows it in the column **Dedicated GPU memory**.
::: if littleMemory
4. If games still stutter, more memory (32 GB) softens it. Check the price first, and whether the board or laptop takes it.
:::
::: if olderSlot
The slot supports an older PCIe generation than the card. Only another board would change that. The steps above are cheaper.
:::
:::
::: variant enough,default
Nothing to do.
:::

## How to check the fix
Play the scene that stuttered again. In Task Manager > Performance > GPU, **Dedicated GPU memory** should stay below its maximum.

## Sources
1. https://www.techspot.com/review/3004-nvidia-rtx-5060-ti-pcie-benchmark/
2. https://www.techspot.com/review/3076-how-much-ram-2026/
