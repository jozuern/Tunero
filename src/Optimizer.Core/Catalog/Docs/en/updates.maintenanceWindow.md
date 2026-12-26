# Updates only at night

## Summary
Windows Update starts downloads, installs and restarts only at night, from 2 to 8 AM or for the hours you choose. A PC that is off every night gets no updates by itself. Pro, Enterprise and Education.

## How it works
Normally updates download and install without a fixed time, and Windows restarts outside of the active hours [2]. The policy "Configure maintenance windows for automatic updates" starts these steps only in a window you set [1][3]. What began in the window can run past its end [3]. The app sets a window that starts at 02:00, lasts 6 hours and repeats every day, for downloading, installing and restarting. You can choose another length from 2 to 10 hours, so that it stays a window at night; the policy itself takes 2 to 24 hours [1]. It needs Windows 11 24H2 with the update KB5077181 or later [1].

## Why it can help
Large updates start at night and not while you play in the evening, and the restart for them comes at night too.

## Evidence
A documented Windows Update policy [1]. Its effect on Windows as you use it has not been tested yet, so it is a preview. No measurement shows a higher frame rate: it only keeps updates away from the time you play.

## Trade-offs & risks
The PC has to be on and awake at night. If it is off or asleep every night, security updates wait, the ones for Microsoft Defender from Windows Update too [3], until you start them yourself. Settings shows that a policy manages updates until you undo it.

## When not to use it
On most PCs: Microsoft made this for kiosks and machines and advises the normal update behavior for PCs with regular users [3]. If yours is off at night, "No update restarts for 18 hours a day" fits better.

## Sources
1. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-update
2. https://learn.microsoft.com/en-us/windows/deployment/update/waas-restart
3. https://learn.microsoft.com/en-us/windows/deployment/update/enforce-update-compliance-maintenance-windows
