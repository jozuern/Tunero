# Microsoft Edge: do not open at Windows start

## Summary
Edge does not open a window by itself when Windows starts, and the setting for it in Edge is locked. Works with Edge 153 and later.

## How it works
Edge has a setting that opens the browser visibly when Windows starts. It is off by default, but Edge shows a banner from time to time that offers to turn it on [1]. The policy LaunchEdgeOnWindowsStartupEnabled set to off makes sure that Edge never opens visibly by itself at Windows start [1]. It applies from Edge 153, also to profiles signed in with a Microsoft account, and takes effect after Edge restarts [1].

## Why it can help
No browser window after you sign in, also if the setting was turned on by accident. If Edge used to open at every start, there is one program less to load at that moment. Frame rate and latency in games do not change.

## Evidence
A documented Edge policy [1]. No measurement of start times is known to us.

## Trade-offs & risks
You can no longer let Edge open at Windows start through its own settings. The policy is only about the visible window: Edge processes that run in the background without a window are a separate setting. Because this is a policy, Edge shows that it is managed by your organization. Undo removes it.

## When not to use it
If you want Edge to open after every start of Windows.

## Sources
1. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies/launchedgeonwindowsstartupenabled
