# Taskbar: only the windows of its display

## Summary
With a taskbar on every display, each one shows only the windows that are open on that display.

## How it works
With a taskbar on all displays [2], Windows has three choices for the buttons of open windows: on every taskbar, on the main taskbar and the one where the window is open, or only where the window is open [1]. The app sets MMTaskbarMode = 2, the last one [1]. If the buttons do not change right away, sign out and in again.

## Why it can help
Each taskbar is shorter and shows what you see on that display.

## Evidence
Microsoft names this value [1], but in another form than the number the app writes, so the number itself is not documented. We have not tested it on Windows ourselves yet, so it is a preview. No effect on frame rate or latency. It only shows with two or more displays and a taskbar on each.

## Trade-offs & risks
To switch to a window you have to know on which display it is open.

## When not to use it
If you want to reach every window from the main taskbar.

## Sources
1. https://learn.microsoft.com/en-us/windows/apps/develop/settings/settings-common
2. https://support.microsoft.com/en-us/windows/experience/personalization/customize-the-taskbar-in-windows
