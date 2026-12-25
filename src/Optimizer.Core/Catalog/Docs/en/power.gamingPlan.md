# Gaming power plan (based on High performance)

## Summary
Creates the plan "Tunero Gaming" as a copy of High performance and activates it. Clocks stay higher between bursts of load. A new plan takes over your screen and sleep times.

## How it works
The app copies the built-in High performance plan, names the copy and makes it active. Microsoft describes High performance as delivering maximum performance at the expense of higher power consumption [1]. On mains power it keeps the processor at its highest performance state, while Balanced matches it to demand, so the clock stays high even at light load [2]. Your other plans are not changed. High performance has times of its own (on the PC we checked, it never goes to sleep by itself), so the new plan takes over what you use now: when the screen turns off, when the PC sleeps or hibernates, and what the power button, the sleep button and the lid do. If the plan already exists, it keeps the times it has. That is also so for a plan Tunero created before version 2.0: it came with the times of High performance. You choose your own on the **Tools** page under **Power and sleep**.

## Why it can help
In games with uneven load, the processor does not have to ramp up its clock first at each burst, which can smooth frame times slightly.

## Evidence
Compared with Balanced on a current desktop, differences are usually small, often within run-to-run variance. Coming from Power saver, the gain depends on the processor and the game.

## Trade-offs & risks
Higher idle power and temperature. The Windows power mode setting is only available with Balanced or plans derived from it, so it disappears while this plan is active [3]. Not offered on laptops, on PCs with Modern Standby (they only allow Balanced [1]) or on Ryzen X3D processors with two chiplets.

## When not to use it
If you already use Ultimate Performance, keep one of the two.

## Sources
1. https://learn.microsoft.com/en-us/windows/win32/power/power-policy-settings
2. https://learn.microsoft.com/en-us/windows-server/administration/performance-tuning/hardware/power/power-performance-tuning
3. https://learn.microsoft.com/en-us/windows-hardware/customize/desktop/customize-power-slider
