# Delete startup entry

## Summary
Deletes this autostart entry (a registry value or key, a Startup folder file or a task of another program), as Autoruns does. Tunero backs it up first, so the Changes page can put it back.

## How it works
Windows runs the command lines in the Run keys every time someone signs in, and the ones in the RunOnce keys once; those in the RunOnce key of the machine run only when an administrator signs in [1]. RunOnceEx is one more run-once key of the machine with the same limit [8]; Tunero lists the commands in the keys below it, and Delete removes one command while the others in its key stay. A Group Policy Run key [5] and the AutoRun value of the Command Processor, which cmd.exe runs each time it starts [4], work the same way, and so do the files in the Startup folders and the scheduled tasks other programs register [2]. Turning an entry off keeps it and marks it as disabled; Delete removes it, the way Autoruns does [2]. Before that, Tunero saves what it deletes: a registry value with its type, and a task as the XML Task Scheduler exports, with its permissions. A file in a Startup folder is not erased, whatever its size: it moves into a folder in Tunero's data that only administrators can open. If that folder is on another drive, Tunero copies the file, compares the copy with it and only then deletes it. Undo writes the value back, moves the file back with its dates, attributes and permissions, or registers the task again from its XML under the same name and account [3], so that a program that set up its task itself can still change it. A task that keeps a stored password is not offered, because it could only be registered again with that password [3].

A program exit monitor is a whole key instead of one value: a key named after a program under SilentProcessExit, whose MonitorProcess value holds a command line Windows can start when that program ends itself or is ended by another process [6]. Delete removes that key, and Tunero saves it first with all its values and subkeys; Undo creates the key again and writes them back. The permissions of the key are not saved: the restored key gets those of the key above it. The monitoring is switched on by a flag in the program's Image File Execution Options key [6]; Delete leaves that flag, while the command line and the reporting mode that starts it [6] go with the key.

Two kinds of Explorer add-ons are a key each, too. An icon overlay handler is a DLL that Explorer asks, for each file and folder, whether to draw its small mark on the icon [12]; it is registered as a key named for it under ShellIconOverlayIdentifiers [9]. A copy hook handler is a key under Directory\shellex\CopyHookHandlers: Explorer calls every registered one before a folder is copied, moved, deleted or renamed, and each can refuse the operation [10]. Delete removes the handler's key, saved first like the key of a monitor, and leaves the program's files and its COM class alone: Explorer just no longer finds the handler in its list. Explorer sets up its icon overlays when it starts [11], and a handler it has loaded stays loaded, so Tunero asks you to sign out and in again. Handlers whose file is in the Windows folder are Windows' own and have no Delete, and the other Explorer add-on lists stay listed only.

## Why it can help
An entry whose program was uninstalled stays in the list and points to a file that is gone; deleting it tidies the list. RunOnce, RunOnceEx, policy Run and AutoRun entries cannot be turned off on the Startup page in Tunero, so Delete is the only way to stop them there. The same holds for a program exit monitor, and one you did not set up for debugging is worth removing: MITRE ATT&CK describes it on its page about Image File Execution Options Injection, a technique attackers use to have their own program started [7]. Icon overlay and copy hook handlers cannot be turned off there either. Windows loads at most fifteen icon overlays [11]; when several programs register their own, the ones beyond that are not loaded, and deleting the handlers of a program you do not use makes room for the others. A copy hook handler you do not need is one check less on every folder operation [10].

## Evidence
Nothing measurable: an entry that points to a missing file costs almost nothing at sign-in. For entries that still run a program, the effect is the same as turning them off. The limit of fifteen icon overlays is Microsoft's own number [11]; Tunero has not measured what a single handler costs in Explorer.

## Trade-offs & risks
The program no longer starts by itself, and it may register the entry or the task again the next time it runs or updates. A RunOnce or RunOnceEx entry an installer left for the next sign-in (finishing an update) does not run; restore it on the Changes page if the program then misbehaves. An updater task that is gone stops the program's automatic updates. A deleted file keeps taking up its space in Tunero's data until you undo the deletion, and Tunero cannot delete a file a program is using. If a file with the same name is in the Startup folder again, Undo does not replace it: move or delete it first. A deleted program exit monitor ends a debugging setup: no dump file and no notification when the program exits [6], until you restore the key. A deleted icon overlay handler takes its program's marks off your icons, and a deleted copy hook handler lets through folder operations its program wanted to check or stop [10]; the program may register either again when it runs or updates.

## When not to use it
For entries you only want to pause: turn them off instead, which keeps them in the list. For RunOnce entries of an installer you just ran: let it finish with a restart first. For the update task of a program you keep: turn it off rather than deleting it, or keep it. For a program exit monitor you set up with GFlags to find out why a program closes: keep it until you are done. For the handlers of a program you still use, such as a sync client whose marks show what is uploaded: they are part of that program.

## Sources
1. https://learn.microsoft.com/en-us/windows/win32/setupapi/run-and-runonce-registry-keys
2. https://learn.microsoft.com/en-us/sysinternals/downloads/autoruns
3. https://learn.microsoft.com/en-us/windows/win32/taskschd/taskfolder-registertask
4. https://learn.microsoft.com/en-us/windows-server/administration/windows-commands/cmd
5. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-admx-logon
6. https://learn.microsoft.com/en-us/windows-hardware/drivers/debugger/registry-entries-for-silent-process-exit
7. https://attack.mitre.org/techniques/T1546/012/
8. https://learn.microsoft.com/en-us/troubleshoot/windows-client/shell-experience/standard-user-cannot-run-commnad-via-runonce
9. https://learn.microsoft.com/en-us/windows/win32/shell/how-to-register-icon-overlay-handlers
10. https://learn.microsoft.com/en-us/windows/win32/shell/how-to-create-copy-hook-handlers
11. https://learn.microsoft.com/en-us/windows/win32/api/shellapi/nf-shellapi-shloadnonloadediconoverlayidentifiers
12. https://learn.microsoft.com/en-us/windows/win32/shell/how-to-implement-icon-overlay-handlers
