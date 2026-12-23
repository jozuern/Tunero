# Windows apps: no reading of text in other windows

## Summary
Windows apps (Store and other packaged apps) can no longer read text from the app in the foreground. Desktop programs are not affected. Pro, Enterprise and Education.

## How it works
Windows can give apps access to the text of the app you are using right now. The policy LetAppsAccessForegroundText decides whether Windows apps may do that; the default leaves the choice to you. The app sets it to Force Deny (2), so Windows apps get no access [1]. The policy covers Windows apps only. Desktop programs, such as most games, launchers and browsers, are not affected. Restart an app that was open when the policy changed.

## Why it can help
A Windows app you installed cannot read along in another window, for example in a chat or an email.

## Evidence
A documented Windows policy; Microsoft lists it for Pro, Enterprise and Education [1]. A privacy setting without effect on frame rate or latency. It stays a preview until a test has shown which tools of Windows itself, such as AI features that work with the text on the screen, no longer work with it.

## Trade-offs & risks
Windows apps that work with the text of the current window, for example to translate it or read it aloud, may stop doing so. You cannot allow it for single apps in Settings until you undo the change.

## When not to use it
If you use a Windows app that is meant to read or process text from other windows.

## Sources
1. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-privacy
