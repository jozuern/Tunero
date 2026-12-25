# Remove a program without a working uninstaller

## Summary
Takes this program out of the list of installed programs, because its own uninstaller is missing or broken. Tunero then looks for what is left of it.

## How it works
Installers register each program as a key of its own under the Uninstall key of the registry, with its name, its folder and the command that removes it. Microsoft describes these values for programs that came with Windows Installer [1]; other installers use the same place. Settings and Tunero show that list. When the file in that command is gone, or crashes, nothing can uninstall the program the normal way, and it stays in the list.

Tunero then deletes this one key and saves it first with all its values. Undo on the Changes page writes it back. The files are not touched by this step: afterwards Tunero lists the program's folder and its shortcuts under **Left behind**, and what you tick there goes to the Recycle Bin.

## Why it can help
The program disappears from the list, and its folder can be removed: as long as the entry is there, Tunero counts the folder as in use and does not offer it.

## Evidence
Nothing measurable. The entry itself costs neither time nor memory; what you get back is the space of the folder.

## Trade-offs & risks
Only the program's own uninstaller knows everything it set up. Settings in the registry, services, drivers and files in other folders can stay. If the program still works, it keeps working, but Windows no longer lists it, and some programs no longer find their own installation for updates.

## When not to use it
When you still have the installer: install the program again over the old one, then uninstall it normally. That removes more. Programs that came with Windows Installer are not offered here, because Windows keeps further records of them. Microsoft describes a troubleshooter for those, in the part for Windows 10 [2].

## Sources
1. https://learn.microsoft.com/en-us/windows/win32/msi/uninstall-registry-key
2. https://support.microsoft.com/en-us/windows/deployment/install-upgrade/fix-problems-that-block-programs-from-being-installed-or-removed
