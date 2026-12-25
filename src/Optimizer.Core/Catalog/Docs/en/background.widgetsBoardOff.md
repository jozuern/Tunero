# Widgets board off

## Summary
Turns off the Widgets board with its weather and news and takes its button off the taskbar. From Windows 11 26H2, Pro and up.

## How it works
The Widgets board opens from the taskbar or with Windows+W and shows weather, news and other cards. Windows has a policy for this board alone, DisableWidgetsBoard: when it is turned on, the board can no longer be opened, and its button disappears from the taskbar [1].

The app writes the value 0, and Microsoft does not document that 0 is the value for off. Its description says 1 [1]. The Group Policy template that ships with Windows 11 build 26300 writes 0 when you turn the policy on, and Windows follows the template: in a VM test on 26H2 Pro, 0 turned the board off, while 1 changed nothing.

The board stops opening at once, and the button goes when you sign in again. Microsoft lists the policy for Windows Insider Preview and for Pro, Enterprise and Education [1]. Tunero offers it from 26H2 on, where it was tested. Unlike the policy for all widgets, it can also be set while the User Choice Protection Driver (UCPD) of Windows runs.

## Why it can help
The board and its news feed no longer open by accident, for example when the mouse touches the taskbar button.

## Evidence
Microsoft describes the policy [1], and the test on 26H2 Pro showed the effect. No published measurement shows an effect on frame rate or memory.

## Trade-offs & risks
No weather or news on the taskbar. If a later Windows follows the description instead of the template, the change has no effect any more and the board is back. Undo removes the value; the empty policy key can stay, because Windows protects it.

## When not to use it
If you use the Widgets board.

## Sources
1. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-newsandinterests
