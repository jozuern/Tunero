# Start: no recently added apps (Home)

## Summary
Start no longer shows apps you installed recently, for your account. For Windows Home.

## How it works
Start can show apps that were installed recently [1]. The app sets ShowRecentList = 0, the value behind that switch in Windows Settings [1]. Microsoft lists the policy for this only for Pro, Enterprise and Education [2]. If Start does not change right away, sign out and in again.

## Why it can help
Start stays tidy, also when an installer brings helper apps you never open.

## Evidence
Microsoft documents the value for reading the setting [1]. We have not tested writing it on Windows Home yet, so it is a preview. No effect on frame rate or latency.

## Trade-offs & risks
You find new apps in the full list or with the search.

## When not to use it
If you start new apps from the recently added ones.

## Sources
1. https://learn.microsoft.com/en-us/windows/apps/develop/settings/settings-common
2. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-start
