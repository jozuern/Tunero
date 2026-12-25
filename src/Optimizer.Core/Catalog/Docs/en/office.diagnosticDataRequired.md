# Microsoft Office: only required diagnostic data

## Summary
Word, Excel and the other Office apps send Microsoft only the required diagnostic data and no optional usage data. Preview: not yet tested on a home PC.

## How it works
Office sends diagnostic data about its own programs in two levels. Required data is the minimum to keep Office secure, up to date and working. Optional data comes on top and helps Microsoft improve products; it may also be used in aggregate to train features based on machine learning [1]. Without the policy, Microsoft says both levels are sent [1]. With a personal account you can also check the setting yourself under File > Account > Account Privacy > Manage Settings. The policy value sendtelemetry set to 1 limits Office to the required level [1]. The value 3 ("Neither") goes further: Office then sends no diagnostic data at all [1]. If it is already set on this PC, Tunero keeps it and shows this switch as on. The policy applies to your Windows account. Close the Office apps and open them again afterwards. The setting covers the desktop apps of Microsoft 365 subscriptions, including Personal, and the retail versions of Office 2024 [2].

## Why it can help
Less data about how you use Office goes to Microsoft. It is a privacy setting and changes neither frame rate nor latency.

## Evidence
Microsoft documents the registry value and its three levels [1]. The page is written for companies; whether every Office on a home PC follows it has not been tested yet, so this is a preview.

## Trade-offs & risks
Microsoft gets fewer hints when something goes wrong in your Office. Required service data for the online features you use is still sent [1]. Office may show that an organization manages this setting. Undo removes the value.

## When not to use it
If your company manages Office on this PC: then its rules apply.

## Sources
1. https://learn.microsoft.com/en-us/microsoft-365-apps/privacy/manage-privacy-controls
2. https://learn.microsoft.com/en-us/microsoft-365-apps/privacy/products-versions-privacy-controls
