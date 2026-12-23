# Widgets board off

## Summary
Meant to turn off only the Widgets board and its taskbar button. Preview: Microsoft's own files disagree about the value, and no test has confirmed the effect yet. Pro and up.

## How it works
The Widgets board opens from the taskbar and shows weather, news and other cards. Microsoft describes a policy DisableWidgetsBoard that is about the board alone: with the value 1 the board can no longer be opened, and its button disappears from the taskbar [1]. The app writes this 1. Microsoft lists the policy for Windows Insider Preview and for Pro, Enterprise and Education [1]. There is a contradiction: the Group Policy template that ships with Windows 11 build 26300 writes 0, not 1, when you turn the same policy on. In the same build, Windows' own policy list has 0 as the default of this policy, that is board allowed, which fits the description and not the template.

The User Choice Protection Driver (UCPD) of Windows guards the neighboring value for all widgets, AllowNewsAndInterests: a VM test on 26H2 Home could not write it while the driver was running. The driver of build 26300 does not contain the name of this newer value, so writing it should work. If Windows refuses it, Tunero says so and nothing is changed. The switch in **Settings > Personalization > Taskbar** works in any case.

## Why it can help
The board and its news feed no longer open by accident, for example when the mouse touches the taskbar button.

## Evidence
Microsoft describes the policy [1]. No published measurement shows an effect on frame rate or memory, and whether the value works on a normal Windows 11 has not been tested yet. That is why this is a preview.

## Trade-offs & risks
No weather or news on the taskbar. If Windows follows the template and not the description, the change has no effect. Undo removes the value.

## When not to use it
If you use the Widgets board. To turn off all widgets, use "Widgets off" instead.

## Sources
1. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-newsandinterests
