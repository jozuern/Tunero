# Scheduled task

## Summary
Turns this scheduled task on or off. Many updaters and launchers use such tasks instead of a startup entry.

## How it works
The task is enabled or disabled in Task Scheduler; its triggers and actions are not changed [1]. Undo restores the previous state.

## Why it can help
A task that starts a program at sign-in can make signing in slower. One that runs on a schedule uses memory and processor time while it runs.

## Evidence
Signing in can only get faster when the task runs at sign-in; the frame rate effect depends on what the program does in the background.

## Trade-offs & risks
Updaters that use the task no longer check for updates on their own; update the program manually now and then.

## When not to use it
For tasks of security software and drivers.

## Sources
1. https://learn.microsoft.com/en-us/sysinternals/downloads/autoruns
