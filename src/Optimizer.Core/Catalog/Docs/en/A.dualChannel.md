# Memory in single channel
::: status Ok,Unknown,Unsupported
# Memory channels
:::

## Summary
::: variant single
::: status Problem
Only one memory module is installed, so the memory runs in single channel with half the bandwidth.
:::
:::
::: variant sameChannel
::: status Problem
All memory modules sit in the same channel, so the memory runs in single channel with half the bandwidth.
:::
:::
::: variant default
::: status Ok
Your memory modules sit in different channels. That is how the memory reaches its full bandwidth.
:::
::: status Unknown,Info,Unsupported
Windows does not tell us whether your memory uses both channels. A tool such as CPU-Z shows it: the channel count should say "Dual".
:::
:::

## Why it matters
::: goal gaming
Desktop processors read memory through two channels at the same time. With modules in only one channel, peak memory bandwidth is cut in half [1]. In a test with 13 games and a very fast graphics card, one module instead of two cost 8 to 11 % of the frame rate, and 2.8 % with a Ryzen 7 9800X3D, whose large cache needs the memory less often [3]. Where the graphics card is the limit, the loss is small [3]. Integrated graphics use the same memory and lose far more: a Ryzen 5 2400G drew about 80 % more frames with two modules [4]. Two modules in the wrong slots (both in channel A) are as slow as a single module.
:::
::: goal everyday,battery,quiet
Desktop processors read memory through two channels at the same time. With modules in only one channel, peak memory bandwidth is cut in half [1]. You notice it in work that moves a lot of data, such as video editing [1], and with integrated graphics, which use the same memory. Two modules in the wrong slots (both in channel A) are as slow as a single module.
:::

## How we detected it
We read every module's slot names (`DeviceLocator` and `BankLabel`) from Windows and map them to channels with the catalog's patterns (for example, "ChannelA-DIMM2" means channel A). If the slot names do not reveal the channel, the result is "Unknown". A single module counts as single channel only when Windows reports it as a regular DIMM or SODIMM. Anything else gives "Unknown", because memory soldered on the mainboard can run in dual channel internally.

## How to fix
::: variant single
::: if x3d
With this processor it is not worth buying memory for this alone: a similar one lost less than 3 % in games [3]. A second module pays off when you need more memory.

:::
1. Add a second module of the same type, size and speed [1]. A matched kit of two is the safer choice: two modules bought one by one do not always run together [3].
2. Install it in the slot the board manual lists for two modules.
:::
::: variant sameChannel
1. Shut down the PC and unplug it.
2. Check the board manual ({{board}}) for the slots used with two modules. ASUS, for example, uses DIMM_A2 and DIMM_B2 [2], which on most boards with four slots are the second and fourth slot from the CPU.
3. Move one module into the other channel.
:::
::: variant default
For two modules, use the slots the board manual recommends (often A2 and B2) [2].
:::

## How to check the fix
Run the scan again. The slots should show two different channels. Tools like CPU-Z show "Dual" as channel count.

## Sources
1. https://www.corsair.com/us/en/explorer/diy-builder/memory/what-is-dual-channel-ram/
2. https://www.asus.com/support/faq/1047257/
3. https://www.tomshardware.com/pc-components/ddr5/single-dimm-ddr5-gaming-works-better-than-you-probably-think-amds-3d-v-cache-chips-drop-less-than-3-percent-one-ddr5-dimm-beats-dual-channel-ddr4-ram
4. https://gamersnexus.net/guides/3244-amd-r5-2400g-memory-kit-benchmarks-and-single-vs-dual-channel
