# Delete startup entry

## Summary
Deletes this autostart entry (a registry value or key, a Startup folder file or a task of another program), as Autoruns does. Tunero backs it up first, so the Changes page can put it back.

## How it works
Windows runs the command lines in the Run keys every time someone signs in, and the ones in the RunOnce keys once [1]. A Group Policy Run key [5] and the AutoRun value of the Command Processor, which cmd.exe runs each time it starts [4], work the same way, and so do the files in the Startup folders and the scheduled tasks other programs register [2]. Turning an entry off keeps it and marks it as disabled; Delete removes it, the way Autoruns does [2]. Before that, Tunero saves what it deletes: a registry value with its type, a file in a Startup folder with its content, a task as the XML Task Scheduler exports. Undo writes the value or the file back, or registers the task again from its XML under the same name and account [3]. A task that keeps a stored password is not offered, because it could only be registered again with that password [3].

A program exit monitor is a whole key instead of one value: a key named after a program under SilentProcessExit, whose MonitorProcess value holds a command line Windows can start when that program ends itself or is ended by another process [6]. Delete removes that key, and Tunero saves it first with all its values and subkeys; Undo creates the key again and writes them back. The permissions of the key are not saved: the restored key gets those of the key above it. The monitoring is switched on by a flag in the program's Image File Execution Options key [6]; Delete leaves that flag, while the command line and the reporting mode that starts it [6] go with the key.

## Why it can help
An entry whose program was uninstalled stays in the list and points to a file that is gone; deleting it tidies the list. RunOnce, policy Run and AutoRun entries cannot be turned off on this page, so Delete is the only way to stop them here. The same holds for a program exit monitor, and one you did not set up for debugging is worth removing: MITRE ATT&CK describes it on its page about Image File Execution Options Injection, a technique attackers use to have their own program started [7].

## Evidence
Nothing measurable: an entry that points to a missing file costs almost nothing at sign-in. For entries that still run a program, the effect is the same as turning them off.

## Trade-offs & risks
The program no longer starts by itself, and it may register the entry or the task again the next time it runs or updates. A RunOnce entry an installer left for the next sign-in (finishing an update) does not run; restore it on the Changes page if the program then misbehaves. An updater task that is gone stops the program's automatic updates. A deleted program exit monitor ends a debugging setup: no dump file and no notification when the program exits [6], until you restore the key.

## When not to use it
For entries you only want to pause: turn them off instead, which keeps them in the list. For RunOnce entries of an installer you just ran: let it finish with a restart first. For the update task of a program you keep: turn it off rather than deleting it, or keep it. For a program exit monitor you set up with GFlags to find out why a program closes: keep it until you are done.

## Sources
1. https://learn.microsoft.com/en-us/windows/win32/setupapi/run-and-runonce-registry-keys
2. https://learn.microsoft.com/en-us/sysinternals/downloads/autoruns
3. https://learn.microsoft.com/en-us/windows/win32/taskschd/taskfolder-registertask
4. https://learn.microsoft.com/en-us/windows-server/administration/windows-commands/cmd
5. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-admx-logon
6. https://learn.microsoft.com/en-us/windows-hardware/drivers/debugger/registry-entries-for-silent-process-exit
7. https://attack.mitre.org/techniques/T1546/012/
