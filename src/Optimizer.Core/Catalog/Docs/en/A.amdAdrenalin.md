# AMD Software settings for gaming

## Summary
::: status Info
AMD Software has settings that matter in games on {{gpu}}, above all FreeSync and Anti-Lag. Tunero cannot read them, so have a look once yourself.
:::
::: status Unknown,Ok,Problem,Unsupported
We could not check whether AMD Software fits this PC.
:::

## Why it matters
Some Radeon features trade image quality or frame rate for power savings or smoothness, and their defaults depend on the driver version and the preset you chose at installation. AMD's settings library (ADLX) can change these values [1], but it is a native library that Tunero does not include, so Tunero explains the settings instead of changing them.

## How we detected it
We found a dedicated Radeon graphics card. Workstation cards (Radeon Pro, FirePro, Instinct) are skipped, because these steps are written for AMD Software: Adrenalin Edition.

## How to fix
Menu names can differ between driver versions.

1. **Gaming > Display:** turn **AMD FreeSync** on if your monitor supports it.
2. **Gaming > Graphics > Radeon Anti-Lag:** on. AMD describes it as reducing input lag when the graphics card is the limit [1].
3. **Radeon Chill:** off, unless you want to limit the frame rate for less heat and noise. Anti-Lag and Chill cannot be on at the same time [1].
4. **Radeon Boost:** off if you notice the lower resolution during fast movement.
5. **Wait for Vertical Refresh:** "Off, unless application specifies". Turn **Enhanced Sync** off if you see stutter with FreeSync.
6. **Record & Stream:** turn off Instant Replay if you do not use it; it records in the background.

## How to check the fix
AMD Software shows the active values per game. The benchmark on the Performance page in Tunero measures the effect.

## Sources
1. https://gpuopen.com/manuals/adlx/adlx-sdk-references/adlx-interfaces/3d-graphics/iadlx3dantilag/setenabled/
