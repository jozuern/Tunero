# Network drives in programs run as administrator

## Summary
Programs run as administrator see the drive letters of your network drives. This removes a separation Windows makes for security; the server's path works without it.

## How it works
When an administrator signs in, Windows creates two linked sessions: a restricted one for the desktop, and one with full rights for programs run as administrator [1]. A drive letter connected in one session does not exist in the other [1]. With EnableLinkedConnections = 1, Windows adds the drive letter to both [1][2]. The change takes effect after a restart [1].

## Why it can help
A program run as administrator, such as a setup, a backup program or Tunero, then finds the files on Z:. Usually you do not need the setting for that: enter the path of the server instead of the letter, for example \\server\share [3].

## Evidence
Microsoft describes the value and what it does [1][2]. Those pages name Windows 7 and Windows Server 2008 R2 and 2012 R2, not Windows 11, and a third page calls the value an unsupported method that reverts a security change [3]. We have not checked it on Windows 11 yet, which is why the tweak is a preview. It has no effect on games.

## Trade-offs & risks
Windows separates the sessions on purpose: drive letters belong to one session for security reasons [3]. With this setting, every program run as administrator reaches your network drives through their letters, a malicious one too. It also works the other way round: a program without administrator rights can connect a drive letter, and programs run as administrator then see it. The setting does not help when Windows is set to ask for a password before a program runs as administrator, because it then uses another session [1].

## When not to use it
Whenever entering the path of the server is enough, on a PC that belongs to a company, and with an account that is no administrator: only administrators have the two linked sessions [3].

## Sources
1. https://learn.microsoft.com/en-us/troubleshoot/windows-client/networking/mapped-drives-not-available-from-elevated-command
2. https://learn.microsoft.com/en-us/previous-versions/windows/it-pro/windows-server-2008-r2-and-2008/ee844140(v=ws.10)
3. https://learn.microsoft.com/en-us/troubleshoot/windows-server/windows-security/cannot-copy-files-from-mapped-drive-to-local-directory
