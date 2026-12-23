# No first sign-in animation

## Summary
Turns off the "Hi" animation at the first sign-in of an account. Microsoft accounts are then not asked about optional services either. Pro, Enterprise and Education.

## How it works
The policy EnableFirstLogonAnimation controls whether users see the first sign-in animation when they sign in to the computer for the first time [1]. The app sets it to 0 [1].

## Why it can help
Useful when you create accounts for others or test with new accounts: the policy makes sure that none of them shows the animation. On a PC that is already set up the gain may be zero: Microsoft writes that accounts added later do not see the animation there while the policy is not set [1].

## Evidence
A documented Windows policy [1]. It changes only the first sign-in of an account; no effect on frame rate or latency.

## Trade-offs & risks
Accounts that sign in with a Microsoft account do not get the prompt for optional services at their first sign-in either [1].

## When not to use it
If you like the welcome animation.

## Sources
1. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-windowslogon
