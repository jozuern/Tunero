# Set leftovers of other tools back to the Windows default

## Summary
Sets the values another tweak tool left behind back to what a fresh Windows has. One change, which you can undo as a whole.

## How it works
Every value in the list goes back to its Windows default: a policy is removed, a setting gets the value Windows ships with, and a service gets its usual start type. The default of each value comes from Microsoft's documentation, a list of the start types per Windows version, or a reading of Windows itself. The app saves the values first; if one of them cannot be written, it takes the others back too, so nothing is left half done.

## Why it can help
Updates, virus protection, the Store or other parts of Windows work again when they were off because of these values. You also get a Windows that behaves as documented, so the next fault is easier to find.

## Evidence
What each value does stands behind it in the scan result. For updates Microsoft states that each monthly one is cumulative and brings the earlier security fixes too [1], so a PC that got none for a while catches up with the next. No gain in frame rate is claimed.

## Trade-offs & risks
A value can be there for a reason you do not know: ask first if somebody else looks after this PC. Services that were off run again and use some memory. Turned back on, Windows Update may install several updates and ask for a restart. With tamper protection on, Windows may refuse to change a policy of Defender; the app then says so and changes nothing.

## When not to use it
If you set one of the values on purpose. On a PC an organization manages the app does not offer this change.

## Sources
1. https://learn.microsoft.com/en-us/windows/deployment/update/release-cycle
