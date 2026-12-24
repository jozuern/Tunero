# Power and sleep

## Summary
When the screen turns off, when the PC goes to sleep, and what the power button and the lid do, separately for mains and battery.

## How it works
Windows keeps these settings in the active power plan: the idle time until the screen turns off [1] and until sleep [2], in seconds, with 0 for never, and an action for the power button [3] and for closing the lid [4]: do nothing, sleep, hibernate or shut down. The app writes the value you choose into the plan that is active now, for mains and battery each on its own. They are the same settings Windows Settings shows under Power.

## Why it can help
A long download, a render or a stream does not end because the PC goes to sleep, and a screen that turns off early saves power and spares an OLED panel.

## Evidence
Documented Windows settings [1][2][3][4]. No effect on frame rate or latency.

## Trade-offs & risks
A PC that never sleeps uses more power. A screen that never turns off can burn in on OLED. Another power plan has its own values: after you change the plan, choose them again. A lid that does nothing keeps a laptop running in a bag, where it gets hot.

## When not to use it
If the times and buttons already do what you want.

## Sources
1. https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/display-settings-display-idle-timeout
2. https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/sleep-settings-sleep-idle-timeout
3. https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/power-button-and-lid-settings-power-button-action
4. https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/power-button-and-lid-settings-lid-switch-close-action
