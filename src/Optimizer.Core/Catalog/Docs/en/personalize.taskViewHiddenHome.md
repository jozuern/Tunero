# Taskbar: no Task View button

## Summary
Hides the Task View button on the taskbar for your account. Win+Tab still opens Task View. For Windows Home.

## How it works
Windows Settings can show or hide the Task View button. The app sets ShowTaskViewButton = 0, the value behind that switch [1]. Microsoft lists the policy for this only for Pro, Enterprise and Education [2]. If the taskbar does not change right away, sign out and in again.

## Why it can help
More room on the taskbar for your apps.

## Evidence
Microsoft names this value [1], but in another form than the number the app writes, so the number itself is not documented. We have not tested it on Windows ourselves yet, so it is a preview. No effect on frame rate or latency.

## Trade-offs & risks
Virtual desktops open with Win+Tab only.

## When not to use it
If you open Task View or desktops with the button.

## Sources
1. https://learn.microsoft.com/en-us/windows/apps/develop/settings/settings-windows-11
2. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-start
