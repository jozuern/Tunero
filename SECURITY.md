# Security

Tunero runs as administrator and changes Windows settings, so security problems matter more than in most apps.

## Reporting a vulnerability

Please do not open a public issue. Use **Report a vulnerability** on the repository's Security tab, or email security@tunero.dev. Include the app version (Settings > About), the Windows build and the steps to reproduce. Fixes ship in a new release, and you are credited in the release notes if you want.

Only the latest release gets fixes.

## In scope

- Anything that gives a non-administrator administrator or SYSTEM rights through the app, for example through files or folders a normal user can write.
- Changes the app makes that its confirmation does not show, or that Undo does not restore.
- Downloads, processes or package managers the app starts without checking where they come from.
- An update the app installs although its release signature (`Tunero.exe.sig`) is missing or does not match.
- Leaks of the VirusTotal API key.

## Known limits

- **Environment variables of .NET:** a profiler, a garbage collector from a file or a diagnostic port set in the user's environment loads before any code of the app runs. Tunero then refuses to continue as administrator and names the variable. Windows' own prompt stands before such a start, unless UAC is off.
- **The optional task after Windows updates** runs as SYSTEM without a prompt, from a folder only administrators can change. It reads the registry and files of the user's account, as every scan does. A task set up by a version up to 1.8 ran as the user and is replaced at the first start of a newer one.
- **A data folder another account put there** is moved aside and deleted. What its owner keeps from being deleted stays as `Tunero.untrusted-<random>` and is not used.
- **Your own ISO under Reinstall Windows:** Tunero lists the files it adds to Windows and leaves its scripts out. It does not check the Windows image or Setup in it, so the result is as trustworthy as that ISO.
- **The storage analyzer** deletes through the Windows shell, which takes a path. If a program swaps an emptied folder for a mount point in that moment, Tunero only notices afterwards; the file is in the Recycle Bin.
