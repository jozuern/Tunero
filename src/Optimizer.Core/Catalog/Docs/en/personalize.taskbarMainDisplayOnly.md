# Taskbar only on the main display

## Summary
With several displays, only the main one shows a taskbar. The others stay free for a game, a video or a full window.

## How it works
"Show my taskbar on all displays" gives every connected display its own taskbar [2]. The app sets MMTaskbarEnabled = 0, the value behind this choice [1]. If the other taskbars do not disappear right away, sign out and in again.

## Why it can help
A second display that shows a stream, a chat or a map all day has no bar at its lower edge.

## Evidence
Microsoft describes the setting [1][2] and names this value, but in another form than the number the app writes, so the number itself is not documented. We have not tested it on Windows ourselves yet, so it is a preview. No effect on frame rate or latency. On a PC with one display nothing changes.

## Trade-offs & risks
The windows on the other displays only have their button on the main taskbar.

## When not to use it
If you switch windows with the taskbar on each display.

## Sources
1. https://learn.microsoft.com/en-us/windows/apps/develop/settings/settings-common
2. https://support.microsoft.com/en-us/windows/experience/personalization/customize-the-taskbar-in-windows
