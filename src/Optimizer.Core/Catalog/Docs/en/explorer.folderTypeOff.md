# File Explorer: no automatic folder types

## Summary
File Explorer no longer checks the files in a folder to choose a view for pictures, music or videos. Large folders can open faster.

## How it works
File Explorer looks at the content of a folder and gives it a template, for example for pictures or music. The app sets FolderType = NotSpecified under Bags\AllFolders\Shell, which gives every folder the general template [1][2]. Microsoft does not document this value. Folders whose view you changed yourself can keep it.

## Why it can help
In folders with hundreds or thousands of files, such as Downloads, the check can delay the list [1][2].

## Evidence
Two guides, the second largely repeating the first, describe the value and its effect [1][2], neither with a measured time. In our test on Windows 11 26H2 a new folder with pictures opened as a plain list instead of large icons. We did not measure how fast large folders open. No effect on games.

## Trade-offs & risks
Folders full of pictures or videos no longer show large thumbnails by themselves. You choose the view with View in File Explorer.

## When not to use it
If you like that picture and music folders get their own view, or if your folders open quickly anyway.

## Sources
1. https://www.windowslatest.com/2024/03/04/windows-11-can-open-big-folders-in-file-explorer-faster-if-you-turn-off-folder-discovery/
2. https://www.wisecleaner.com/think-tank/821-How-to-Disable-or-Enable-Folder-Type-Discovery-in-Windows-11.html
