# Graphics card PCIe link

## Summary
::: variant slotLimited
::: status Problem,Info
{{gpu}} runs with fewer PCIe lanes than it supports because the slot offers fewer lanes. Usually it sits in the wrong slot or shares lanes.
:::
:::
::: variant trainedDown
::: status Problem,Info
{{gpu}} runs with fewer PCIe lanes than it supports. Typical causes are the slot, a riser cable, a card that is not fully seated or shared lanes.
:::
:::
::: variant designLimited
{{gpu}} runs with fewer PCIe lanes than its maximum. In laptops the graphics chip can be wired with fewer lanes by design.
:::
::: variant fullBandwidth
::: status Ok
{{gpu}} runs with {{lanes}} PCIe lanes. With PCIe {{gen}}.0 that is as fast as 16 lanes of PCIe 4.0. In a test it cost about 1 %, so there is nothing to do.
:::
:::
::: variant underLoad
::: status Problem,Info
Under load, {{gpu}} only reached PCIe {{loadGen}}.0, although card and slot support PCIe {{gen}}.0. A riser cable, a badly seated card or a BIOS setting can cause that.
:::
:::
::: variant default
::: status Ok
{{gpu}} uses all the PCIe lanes it supports.
:::
::: status Unknown,Info,Unsupported
Windows does not report the PCIe connection of this graphics card. The free tool GPU-Z shows it as the bus interface.
:::
:::

## Why it matters
The graphics card exchanges data with the processor over PCIe lanes. A card made for x16 that runs at x8 or x4 has half or a quarter of the bandwidth, and each older PCIe generation halves it again. TechPowerUp measured what that costs a GeForce RTX 5090: about 1 % with PCIe 5.0 x8, about 4 % at 1080p and 1440p with PCIe 3.0 x16, and 6 to 11 % with PCIe 4.0 x4 [2]. A slower card loses less, unless a game needs more video memory than the card has. Cards built with fewer lanes, for example x8, are compared with their own maximum, so they are not reported.
::: variant designLimited
In a laptop the lanes are fixed by the maker, so there is nothing to change.
:::
::: variant fullBandwidth
Some boards give the graphics card only 8 lanes when a fast SSD sits in a certain M.2 slot. With PCIe 5.0 that hardly matters [2].
:::
::: variant underLoad
A card built with 8 lanes feels an older generation most, because it has no lanes to spare.
:::

## How we detected it
We read the current (negotiated) and maximum PCIe link width of the graphics card and the maximum of the slot (port) above it from Windows. The link width is the number of lanes the link uses [1]. Some cards (AMD Radeon RX 5000 and newer) contain a PCIe switch; we skip it to reach the link between card and slot. We judge lanes and generation together. The generation drops at idle to save power, so the scan takes the highest one that both card and slot support. Fewer lanes that still carry as much as PCIe 4.0 x16 count as fine, down to half of that as a note, and a quarter or less (PCIe 3.0 x8, PCIe 4.0 x4) as a problem. Many boards do not report the slot's maximum. Then the link counts as fine only if it ran that fast during the scan or the throttle check, and otherwise you get a note instead of a problem.

The generation under load comes from the throttle check on the Performance page in Tunero, which asks the NVIDIA driver once per second [3]. We take the highest value while the card was more than half busy and in one of its fast performance states (P0 to P2), and only from a check of the last 30 days.

## How to fix
::: variant slotLimited
1. Check the board manual for the slot connected to the CPU with x16 lanes, usually the top long slot.
2. Move the card there.
3. Check the manual for lane sharing as well: on some boards, using certain M.2 slots splits the graphics card slot to x8.
:::
::: variant trainedDown
1. Shut down, unplug, and reseat the card firmly; make sure the slot latch closes.
2. If you use a riser cable (vertical mount), try without it or with a riser for the right PCIe generation.
3. Check the board manual for lane sharing: some M.2 slots take lanes from the graphics card slot.
:::
::: variant underLoad
::: include recoveryKey 4 5
::: include openBios
1. In the BIOS, look for the PCIe speed of the graphics card slot (**PCIe Speed**, **PEG Link Speed** or **PCIEX16 Link Speed**) and set it to **Auto**.
1. If you use a riser cable (vertical mount), try without it or with one made for the PCIe generation of the card.
1. Shut down, unplug, and reseat the card firmly. Clean dust out of the slot first.
1. Run the throttle check on the Performance page in Tunero again while a game runs.

::: include noStart 6 7
:::
::: variant designLimited,fullBandwidth,default
Nothing to do.
:::

## How to check the fix
Run the scan again. The current width should equal the card's maximum. The generation under load only changes after a new throttle check. GPU-Z also shows the bus interface (it has a load test to show the generation under load).

## Sources
1. https://learn.microsoft.com/en-us/windows-hardware/drivers/ddi/ntddk/ns-ntddk-_pci_express_link_status_register
2. https://www.techpowerup.com/review/nvidia-geforce-rtx-5090-pci-express-scaling/33.html
3. https://docs.nvidia.com/deploy/nvml-api/api/group__nvmlDeviceQueries.html
4. https://learn.microsoft.com/en-us/windows/security/operating-system-security/data-protection/bitlocker/recovery-overview
5. https://support.microsoft.com/en-us/windows/security/encryption/find-your-bitlocker-recovery-key
6. https://www.asus.com/support/faq/1014276/
7. https://www.asus.com/support/faq/1040820/
