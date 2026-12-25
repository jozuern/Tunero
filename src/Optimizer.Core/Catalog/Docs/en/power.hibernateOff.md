# Hibernation off

## Summary
Turns hibernation off and deletes hiberfil.sys, whose size is a share of your RAM, so it frees that disk space. Also disables Fast Startup.

## How it works
The app runs powercfg /hibernate off [1]. Windows deletes the hibernation file and removes Hibernate and Fast Startup. Undo runs powercfg /hibernate on and gives the file the size or type it had before, with the options Microsoft documents for that [1]. If a version before 2.0 made the change, Tunero does not know what the file was like: hibernation then comes back with the size Windows chooses.

## Why it can help
Frees the space of the hibernation file on the system drive, which helps when space is short. It does not make the PC faster, and turning it on after a shutdown takes longer without Fast Startup [4].

## Evidence
No frame-rate effect.

## Trade-offs & risks
No more Hibernate option and no Fast Startup. When a laptop's battery runs empty, Windows saves your work and turns the laptop off [3]. Without hibernation, work you have not saved can be lost. Laptops with Modern Standby also hibernate after a set battery drain during sleep, so the battery is not empty when you open the lid [2]. The tweak is therefore blocked on laptops. Undo restoring a custom file size or the reduced type has only been tested in a simulation so far, not on a real PC. If it fails, the result says so, and hibernation is on with the size Windows chooses.

## When not to use it
Do not use on laptops, or if you use Hibernate.

## Sources
1. https://learn.microsoft.com/en-us/windows-hardware/design/device-experiences/powercfg-command-line-options
2. https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/adaptive-hibernate
3. https://support.microsoft.com/en-us/windows/shut-down-sleep-or-hibernate-your-pc-2941d165-7d0a-a5e8-c5ad-8c972e8e6eff
4. https://learn.microsoft.com/en-us/windows-hardware/drivers/kernel/distinguishing-fast-startup-from-wake-from-hibernation
