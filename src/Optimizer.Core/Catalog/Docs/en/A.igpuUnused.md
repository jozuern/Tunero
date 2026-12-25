# Integrated graphics enabled but unused
::: status Ok,Unknown,Unsupported
# Integrated graphics
:::

## Summary
The processor's own graphics are on, but no monitor uses them. That costs no frame rate. Leave it as it is.

## Why it matters
With a graphics card installed and no display on the integrated graphics, they are idle. They are still useful for hardware video encoding (for example Intel Quick Sync in OBS or video editors) and for extra monitor outputs.

## How we detected it
We check that both an integrated and a dedicated GPU are active and that no display is connected to the integrated one.

## How to fix
::: status Ok,Info
Nothing to do. If a game or program ever uses the wrong graphics chip, you do not need the BIOS: open **Settings > System > Display > Graphics**, select it under **Custom options for apps**, select **Options**, choose **High performance** and select **Save** [1].
:::

## How to check the fix
No check needed.

## Sources
1. https://support.microsoft.com/en-us/windows/hardware/display-graphics/optimizations-for-windowed-games-in-windows-11
