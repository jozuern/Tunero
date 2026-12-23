# Start: hide name and profile picture

## Summary
Start no longer shows your account name and picture. Useful when you stream or share your screen. A policy for Pro, Enterprise and Education; preview until tested.

## How it works
Start shows the name and picture of the signed-in account. With a Microsoft account that is often your real name. The policy HideUserInformation set to 1 removes both from Start [1]. Microsoft lists it for Pro, Enterprise and Education, for now under Windows Insider Preview [1]. Since update KB5120998 from August 2026, Windows 11 24H2 and 25H2 also have a switch for this: **Settings > Personalization > Start > Hide your name and profile picture on Start** [2]. If Start does not change right away, sign out and in again.

## Why it can help
Viewers of a stream, a recording or a shared screen do not read your name when you open Start.

## Evidence
Microsoft documents both the policy [1] and the switch [2]. The policy itself has not been tested on a normal Windows 11 yet, so this is a preview. No effect on frame rate or latency.

## Trade-offs & risks
Your account details still show when you open the account menu in Start [3]. Your name can also appear elsewhere, for example in the Settings app or in folder paths. The switch in Settings may be locked until you undo the change.

## When not to use it
If several people use this PC and you want to see at a glance who is signed in.

## Sources
1. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-start
2. https://support.microsoft.com/en-us/servicing/os/windows-11/2026/08/kb5120998-windows-11-24h2-25h2-update
3. https://www.elevenforum.com/t/hide-or-show-account-name-and-profile-picture-on-start-menu-in-windows-11.47137/
