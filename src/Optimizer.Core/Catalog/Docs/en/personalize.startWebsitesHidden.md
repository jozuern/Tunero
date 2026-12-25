# Start: no recommended websites

## Summary
Removes personalized website recommendations from Start. Recent files and new apps stay. A documented policy for Pro, Enterprise and Education.

## How it works
Next to recent files and new apps, the Recommended section of Start (called Recent since August 2026) can also suggest websites. The policy HideRecommendedPersonalizedSites set to 1 hides these suggestions and leaves the rest of the section alone [1]. Microsoft lists it for Pro, Enterprise and Education from Windows 11 22H2 [1]. If Start does not change right away, sign out and in again.

## Why it can help
Start shows your files and apps and no website suggestions. Nobody who looks at your screen sees what kind of websites Windows suggests to you.

## Evidence
A documented Windows policy [1]. No effect on frame rate or latency.

## Trade-offs & risks
You lose shortcuts to websites Windows would have suggested. Start may show a note that some settings are managed by your organization.

## When not to use it
If you open websites from Start. If you want the whole section gone, use "Start without Recommended" instead.

## Sources
1. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-start
