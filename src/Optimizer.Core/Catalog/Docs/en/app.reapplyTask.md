# Apply changes again after Windows resets them

## Summary
Two minutes after you sign in, Tunero starts on its own for a moment and applies those of your changes again that a Windows update has reset, then ends.

## How it works
Turning this on registers a scheduled task for your account in Task Scheduler's Tunero folder; another administrator who turns it on gets their own. It starts when you sign in, after a delay of two minutes [1][2], and Windows runs it as SYSTEM [3], so it needs no confirmation. It runs Tunero with `--reapply` and the ID of your account: Tunero scans the PC like the Overview, takes the changes that are no longer in place, keeps those reset since a Windows update (the Windows version changed after you applied them, or after Tunero last found them in place), and applies them again, then ends. A change you turned back yourself in Windows stays as you left it, and so does a setting two of your changes set differently (a tweak and the Services & tasks page on one service); the Overview shows them for you to decide. One you decided to leave as it is stays that way. When Windows was set back to an earlier version (System Restore, an uninstalled update), the changes that went with it are left alone, also after the next update. Previews, Expert changes, boot-critical changes and those that can affect anti-cheats are never applied this way; the Overview names them, and they stay on the Changes page for you to decide. The next time you open Tunero, the Overview says once what was applied again. Nothing else changes, and no Tunero process keeps running. The task is a change like any other: the Changes page lists it, and undo removes it.

The task runs as SYSTEM and not as you, because a .NET program reads settings from environment variables before it starts, and one of them loads a DLL into it [4]. Any program you run can set variables for your account. In the window, Windows' prompt stands in between; the task has none. Variables of your account do not reach SYSTEM. Up to version 1.8 the task ran as your account; Tunero replaces such a task the next time it starts.

The task can only be set up when Tunero's exe is in a folder only administrators can change (Program Files, or a machine-wide winget or Chocolatey install): it runs the exe with system rights without asking, and an exe in Downloads could be replaced by any program you run.

## Why it can help
A Windows update can put values back to Windows' defaults. Without the task, the Overview names them the next time you open Tunero; with it, they are back without a visit. After a repair that keeps the same Windows version, the task applies nothing and the Overview names the changes.

## Evidence
No speed effect of its own: it only keeps the effect of the changes you already chose. The run takes a few seconds after sign-in, about as long as a scan.

## Trade-offs & risks
Tunero runs with the highest rights at every sign-in, for a few seconds and without a prompt. It then reads the registry and the files of your account as every scan does, so an undiscovered fault in that reading would weigh more here than in a window you opened yourself. SYSTEM is not tied to your sign-in [5]: the keyboard shortcuts of the accessibility features, the menu and hover delays and the refresh rate of a display stay listed on the Overview for you, and some settings of your account count from the next sign-in.

A change Windows reset on purpose (a new default that fixes a problem, or a setting an administrator's policy controls) comes back too. Each run that applies something adds a line to the change log and, with System Protection on, a restore point. If you move or delete the exe, the task fails until you turn it off and on again from the new place. Uninstalling Tunero through its own Settings page (Settings > Uninstall) removes the task.

## When not to use it
When you want to see what an update reset before anything is applied again: the Overview names each one, and you choose there. On a PC that other people manage.

## Sources
1. https://learn.microsoft.com/en-us/windows/win32/taskschd/logon-trigger-example--xml-
2. https://learn.microsoft.com/en-us/windows/win32/taskschd/taskschedulerschema-delay-logontriggertype-element
3. https://learn.microsoft.com/en-us/windows/win32/taskschd/security-contexts-for-running-tasks
4. https://learn.microsoft.com/en-us/dotnet/core/runtime-config/debugging-profiling
5. https://learn.microsoft.com/en-us/windows/win32/services/localsystem-account
