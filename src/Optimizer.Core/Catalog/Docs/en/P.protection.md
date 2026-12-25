# Virus protection, firewall and User Account Control

## Summary
::: status Ok
Windows reports nothing wrong with virus protection, the firewall and User Account Control.
:::
::: status Unknown,Unsupported,Info
Windows did not say how this PC is protected. Open Windows Security and look there.
:::
::: status Problem
::: variant antivirus
Windows reports that virus protection is off, paused, expired or out of date.
:::
::: variant firewall
Windows reports that the firewall is off.
:::
::: variant uac
Windows reports that User Account Control is off or set too low.
:::
::: variant updates
Windows reports that updates are not set to install automatically.
:::
::: variant several
Windows reports that more than one part of its protection needs attention. The details name them.
:::
::: variant default
Windows reports that a part of its protection needs attention.
:::
:::

## Why it matters
Virus protection checks files before they run, the firewall keeps strangers on the network out, and User Account Control asks before a program gets administrator rights, which limits what malicious code can do [2]. Each of them is on in a fresh Windows. They go off when a trial of an antivirus program runs out, when a tweak script switched them off, or when malware did.

## How we detected it
We ask Windows Security Center, the service behind the Windows Security app, once for each kind of protection [1]. It answers for the program that does the job, Microsoft's or another one. "Needs attention" is its own verdict, not ours: "the computer may be at risk" [3]. If the service does not run, the answer is unknown and never "off". An antivirus program that is updating itself can be reported for a few minutes.

## How to fix
::: status Ok
Nothing to do.
:::
::: status Unknown,Unsupported,Info
Open Windows Security from the Start menu. Every area should have a green check mark. If the app shows nothing, the result about what other tools left behind says whether its service was turned off.
:::
::: status Problem
Scan again first if your antivirus program has just been updated or the PC has just started.
::: if antivirus
**Virus protection:** open Windows Security > Virus & threat protection. It names the program in charge and what is missing. If a trial has run out, renew it or uninstall the program: Windows then turns Microsoft Defender on again by itself [4]. Restart the PC after uninstalling.
:::
::: if firewall
**Firewall:** open Windows Security > Firewall & network protection and turn it on for every network. If a game or program did not work, allow that one there instead of turning the firewall off.
:::
::: if uac
**User Account Control:** search the Start menu for "Change User Account Control settings" and move the slider to the second step from the top. Restart the PC if it was off.
:::
::: if updates
**Updates:** open Settings > Windows Update. A line at the top says if a policy manages the updates.
:::
If a switch is locked or turns itself off again, look for a result about what other tools left behind in this scan. A switch that keeps turning off can also be a sign of malware: run a full scan with Windows Security.
:::

## How to check the fix
Scan again. The lines of the result in Tunero should read OK.

## Sources
1. https://learn.microsoft.com/en-us/windows/win32/api/wscapi/nf-wscapi-wscgetsecurityproviderhealth
2. https://learn.microsoft.com/en-us/windows/security/application-security/application-control/user-account-control/
3. https://learn.microsoft.com/en-us/windows/win32/api/wscapi/ne-wscapi-wsc_security_provider_health
4. https://learn.microsoft.com/en-us/defender-endpoint/microsoft-defender-antivirus-compatibility
