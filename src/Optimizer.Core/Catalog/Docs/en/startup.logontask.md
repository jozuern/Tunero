# Scheduled task

## Summary
Turns this scheduled task on or off. Many updaters and launchers use such tasks instead of a startup entry.

## How it works
The task is enabled or disabled in Task Scheduler [1]; its triggers and actions are not changed. Tunero then reads the task again: when Windows does not accept the change, it fails with a message instead of looking done. Undo restores the previous state.

## Why it can help
A task that starts a program at sign-in can make signing in slower. One that runs on a schedule uses memory and processor time while it runs.

## Evidence
Signing in can only get faster when the task runs at sign-in; the frame rate effect depends on what the program does in the background. Many of Windows' own tasks run only when the PC is idle and plugged in [2], so turning them off gains nothing in a game.

## Trade-offs & risks
Updaters that use the task no longer check for updates on their own; update the program manually now and then.

Windows' own tasks can only be turned off with "Allow risky changes" in Settings, and what they do then no longer happens. Tasks for updates, the protection of the PC, repairs, the clock, drives, devices, sign-in and the network stay on: Tunero does not switch them. A few others belong to the system alone, and Windows refuses the change also to administrators [3].

## When not to use it
For tasks of security software and drivers, and for a task of Windows whose purpose you do not know.

## Sources
1. https://learn.microsoft.com/en-us/windows/win32/api/taskschd/nf-taskschd-iregisteredtask-put_enabled
2. https://learn.microsoft.com/en-us/windows/win32/taskschd/task-maintenence
3. https://learn.microsoft.com/en-us/previous-versions/windows-server/it-pro/windows-server-2019/remote/remote-desktop-services/rds-vdi-recommendations-2004
