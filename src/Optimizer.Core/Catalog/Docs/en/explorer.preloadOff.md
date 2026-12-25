# File Explorer: no preloading in the background

## Summary
Windows no longer keeps a hidden File Explorer window ready in the background. That saves a little memory, but File Explorer opens a bit slower. Pro, Enterprise and Education.

## How it works
To open File Explorer faster, Windows can create a window in the background before you need it. The policy DisableFileExplorerPrelaunch set to 1 stops that [1]. Microsoft lists it for Pro, Enterprise and Education from Windows 11 24H2 build 26100.8099 [1]. Sign out and in again so that no window created earlier stays open. You find the same choice in the folder options of File Explorer: **View > Enable window preloading for faster launch times** [3].

## Why it can help
It frees a small amount of memory. Windows Latest measured about 35 MB in a virtual machine with 4 GB of RAM: 32.4 MB without and 67.4 MB with preloading [2]. That can matter at most on a PC with very little RAM.

## Evidence
A documented Windows policy [1]; its registry value comes from the Group Policy template of Windows 11 (Explorer.admx). One measurement of the memory in a preview version of Windows in November 2025 [2]. No measurement shows an effect in games.

## Trade-offs & risks
File Explorer opens more slowly. In the same test, preloading made it open faster, also under full load, and the author found the 35 MB worth it [2].

## When not to use it
On most PCs: with 8 GB of RAM or more, 35 MB make no noticeable difference, and the faster start is worth more.

## Sources
1. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-fileexplorer
2. https://www.windowslatest.com/2025/11/28/tested-windows-11s-faster-file-explorer-preloaded-is-still-slower-than-windows-10-and-uses-additional-ram/
3. https://www.elevenforum.com/t/enable-or-disable-preloading-file-explorer-in-windows-11.42282/
