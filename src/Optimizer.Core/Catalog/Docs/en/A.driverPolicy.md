# Drivers Windows does not let load
::: status Ok,Unknown,Unsupported
# Blocked drivers
:::

## Summary
::: variant blocked
::: status Problem
::: if one
Windows blocks this old driver: {{names}}. What needs it no longer works. Look for a newer version.
:::
::: ifnot one
Windows blocks {{drivers}} old drivers: {{names}}. What needs them no longer works. Look for newer versions.
:::
:::
:::
::: variant vulnerable
::: if one
Windows blocked this driver because it has a known security hole: {{names}}. Update or remove the program it belongs to.
:::
::: ifnot one
Windows blocked {{drivers}} drivers with a known security hole: {{names}}. Update or remove the programs they belong to.
:::
:::
::: variant later
::: if one
This old driver still loads, but Windows will block it later: {{names}}. Look for a newer version now.
:::
::: ifnot one
{{drivers}} old drivers still load, but Windows will block them later: {{names}}. Look for newer versions now.
:::
:::
::: variant default
::: status Ok
Windows noted no driver in the last 30 days that it blocks or will block.
:::
::: status Unknown,Info,Unsupported,Problem
We could not read Windows' log about drivers, so we do not know whether it blocks one. Scan again.
:::
:::

## Why it matters
A driver works in the core of Windows and can do everything there.
::: variant blocked,later,default
Since 2026 Windows 11 only trusts drivers certified by Microsoft (WHCP) and a list of known older ones [1]. First Windows only takes note of the others. After at least 30 days, 250 hours of use and three restarts without such a driver it starts to block them [1]. A driver for an old steering wheel, capture card or fan control then no longer loads, and the device or program stops working without saying why.
:::
::: variant vulnerable
Attackers use drivers with a known hole to get into the core of Windows. Microsoft keeps a list of them, and Windows does not load what is on it [2][3]. The program the driver belongs to then works only in part or not at all.
:::

## How we detected it
We read events 3076 (would be blocked) and 3077 (blocked) of the last 30 days from the CodeIntegrity log and keep those of the Windows Driver Policy [1] and of the list of vulnerable drivers [2][3]. Rules of a company or of Smart App Control are left out. No entry means that Windows noted none, not that every driver on this PC is new.

## How to fix
::: variant blocked,later
1. Open Settings > Windows Update > **Advanced options** > **Optional updates** and look for a newer driver there [1].
1. If there is none, look on the page of the device's or program's maker, or ask whether there is a version certified by Microsoft (WHCP) [1].
1. If you no longer use the device or program, uninstall it: then its driver goes too.
1. Do not turn the policy off. Microsoft warns that this lowers the security of the PC [1].
:::
::: variant vulnerable
1. Update the program the driver belongs to. Its maker can say which version works without the old driver [2].
1. If there is no newer version, uninstall the program. Do not turn the protection off for it.
:::
::: variant default
Nothing to do.
:::

## How to check the fix
Restart the PC and run the scan again. Old entries stay listed for 30 days: the date must not move on.

## Sources
1. https://support.microsoft.com/en-us/windows/hardware/drivers/the-windows-driver-policy
2. https://support.microsoft.com/en-us/help/5094459
3. https://learn.microsoft.com/en-us/windows/security/application-security/application-control/app-control-for-business/operations/inbox-appcontrol-policies
