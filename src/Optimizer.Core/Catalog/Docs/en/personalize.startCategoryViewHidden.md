# Start: no category view

## Summary
Start lists all apps as a grid instead of grouping them by category, and Windows stops sorting your apps into categories in the background. Pro, Enterprise and Education.

## How it works
The newer Start menu can group all apps by category, such as games or productivity, and uses that view by default [2]. The policy HideCategoryView set to 1 removes this view from the choices, so Start uses the grid by default [1]. It also stops the background task that sorts your apps into categories [1]. Microsoft lists the policy for Pro, Enterprise and Education [1]. Its two pages differ on the version: the policy list shows it for Windows Insider Preview [1], the page about Start from Windows 11 24H2 with update KB5067036 [2]. If Start does not change right away, sign out and in again.

## Why it can help
You find apps in the grid in alphabetical order and not in groups Windows chose for you. A small background task also goes away. Nobody has measured an effect on games, and we do not expect one.

## Evidence
A policy that Microsoft documents on two pages [1][2]. In our test on Windows 11 Pro 26H2 the view menu in Start no longer offered Category, only Grid and List. No effect on frame rate or latency is known.

## Trade-offs & risks
You cannot choose the category view until you undo the change. Start may show a note that some settings are managed by your organization.

## When not to use it
If you like apps grouped by category.

## Sources
1. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-start
2. https://learn.microsoft.com/en-us/windows/configuration/start/policy-settings
