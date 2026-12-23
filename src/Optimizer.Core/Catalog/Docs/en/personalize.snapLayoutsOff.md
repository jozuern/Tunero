# Snap: no layouts on maximize button and screen top

## Summary
Hovering over the maximize button or dragging a window to the top of the screen no longer shows snap layouts.

## How it works
Settings has separate switches for snap layouts on the maximize button (the Snap flyout) and at the top of the screen (the Snap bar) [1]. The app sets EnableSnapAssistFlyout and EnableSnapBar to 0. Microsoft describes the switches [1] but does not document the registry values behind them; the app writes the values Windows itself stores for the switches. A test on real Windows 11 26H2 confirmed the effect, and undo removed it again.

## Why it can help
No layout box pops up while you move or maximize windows.

## Evidence
A personal preference without effect on frame rate or latency.

## Trade-offs & risks
You no longer reach the layouts with the mouse. Microsoft names Windows + Z as another way to open them [1]; Tunero has not tested whether it still works with the switches off.

## When not to use it
If you arrange windows with the layouts.

## Sources
1. https://support.microsoft.com/en-us/windows/experience/snap-your-windows
