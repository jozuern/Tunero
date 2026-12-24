# Start: show all pins

## Summary
Start opens with the whole list of your pinned apps instead of only the first rows.

## How it works
Start shows some rows of your pinned apps, with "Show all" next to them for the rest [2]. The app sets ShowAllPinsList = 1, the value behind this choice in Windows Settings [1]. If Start does not change right away, sign out and in again.

## Why it can help
With many pinned apps you reach each of them without another click.

## Evidence
A documented Windows setting [1][2]. No effect on frame rate or latency.

## Trade-offs & risks
The recommendations and the list of all apps move further down in Start.

## When not to use it
If you have only a few pinned apps, or start apps mostly from the full list.

## Sources
1. https://learn.microsoft.com/en-us/windows/apps/develop/settings/settings-windows-11
2. https://support.microsoft.com/en-us/windows/pin-and-unpin-apps-to-the-start-menu-10c95188-5f75-bb6c-3fab-cfd678ac8476
