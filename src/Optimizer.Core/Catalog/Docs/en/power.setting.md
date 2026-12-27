# Power plan settings

## Summary
One setting of the active power plan, also one that Windows hides, set to a value Windows allows for it, separately for mains and battery.

## How it works
A Windows power plan holds many settings, most of them hidden from the power options, each with one value for mains and one for battery. The app writes the value you choose into the plan that is active now and activates the plan again, so that Windows takes it over right away [1]. It offers only values that Windows itself lists for the setting, shows the default for this kind of plan [2] and leaves a setting alone that a Group Policy sets [3]. Whether Windows hides the setting stays as it is.

## Why it can help
You see and change what otherwise needs powercfg and long ids, for example how fast the processor reacts to load, or how long a drive waits before it rests. Each change has its own undo.

## Evidence
The functions are documented by Microsoft [1][2][3], and Microsoft describes many of the settings, mainly for PC makers [4]. What a single value does depends on the PC and is not measured here. The app promises no gain.

## Trade-offs & risks
It depends on the setting. Processor settings can mean lower performance or more heat, display settings can mean a screen that never turns off, sleep settings can mean a PC that never sleeps or no longer wakes for a task, and settings for the wireless adapter or for standby can slow down or cut the network. One setting decides whether you have to sign in yourself after sleep: turned off, anyone who wakes the PC can use it. Another power plan has its own values.

## When not to use it
If you do not know what a setting does, or nothing bothers you about the way the PC behaves now.

## Sources
1. https://learn.microsoft.com/en-us/windows/win32/api/powersetting/nf-powersetting-powerwriteacvalueindex
2. https://learn.microsoft.com/en-us/windows/win32/api/powrprof/nf-powrprof-powerreadacdefaultindex
3. https://learn.microsoft.com/en-us/windows/win32/api/powrprof/nf-powrprof-powersettingaccesscheck
4. https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/configure-power-settings
