# Open and print more than 15 files at once

## Summary
Keeps Open, Print and Edit in the right-click menu when you select more than 15 files, up to 99. Preview: Microsoft describes the value for Windows 10.

## How it works
When you select more than 15 files, File Explorer removes Open, Print and Edit from the right-click menu. That is intended: it keeps you from opening or printing a large number of files by accident [1]. The value MultipleInvokePromptMinimum sets this limit; it is 15 by default. The number has to be greater than the number of files you want to open [1]. The app sets 100, so up to 99 files work. The change applies after you sign out and in again or restart File Explorer [1].

## Why it can help
You can open or print a larger selection in one go, for example photos or invoices, and do not have to split it into groups of 15.

## Evidence
Microsoft documents the value for Windows 10 [1]. A test on Windows 11 is still missing, so this is a preview. No effect on frame rate or latency.

## Trade-offs & risks
The protection against slips gets weaker: one wrong click can open or print up to 99 files. Microsoft advises raising the value only to a reasonable number and only where it is needed [1].

## When not to use it
If you rarely open more than 15 files at once.

## Sources
1. https://learn.microsoft.com/en-us/troubleshoot/windows-client/shell-experience/context-menus-shortened-select-over-15-files
