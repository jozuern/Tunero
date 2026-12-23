# Notification center removed from the taskbar

## Summary
Removes the notification center from the notification area of the taskbar. Notifications that arrive while you are away cannot be read later.

## How it works
The policy "Remove Notifications and Action Center" (DisableNotificationCenter = 1) removes notifications and the action center from the notification area at the right end of the taskbar [1]. You can still read notifications when they appear, but not review the ones you missed [1]. It takes effect after a restart [1].

## Why it can help
One fewer panel to open by mistake, for example on a touch screen or with a misplaced click in a game.

## Evidence
A documented Windows policy [1]. No effect on frame rate or latency.

## Trade-offs & risks
Missed notifications are gone once they disappear. The calendar that opens from the clock goes too, because it is part of the notification center [2]. Undo brings both back after the next restart.

## When not to use it
If you read notifications later from the list or use the calendar in the taskbar.

## Sources
1. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-admx-taskbar
2. https://learn.microsoft.com/en-us/troubleshoot/windows-client/shell-experience/taskbar-calendar-does-not-open
