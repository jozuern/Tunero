# Microsoft Office: optional online features off

## Summary
Turns off the optional connected experiences in Office, such as online pictures from Bing, 3D maps, online videos and the Office Store for add-ins. Preview: not yet tested on a home PC.

## How it works
Some Office features use online services that are not part of the Office license itself, many of them powered by Bing. Microsoft calls them optional connected experiences. Among them are 3D Maps, map charts, Insert Online Pictures, PowerPoint QuickStarter, Insert Online Video, the weather bar in Outlook and the Office Store [2]. The policy value controllerconnectedservicesenabled set to 2 turns this group off [1]. It applies to your Windows account. Close the Office apps and open them again afterwards. It covers the desktop apps of Microsoft 365 subscriptions, including Personal, and the retail versions of Office 2024 [3].

## Why it can help
Office sends no search terms to Bing and other services through these features. It changes neither frame rate nor latency.

## Evidence
Microsoft documents the registry value [1] and lists the features [2]. The pages are written for companies; the effect on a home PC has not been tested yet, so this is a preview.

## Trade-offs & risks
The features named above no longer work; their buttons are grayed out or show a message [1]. Saving to OneDrive and working on a document together belong to another group and stay [1]. With a personal Microsoft account the tweak may change little: Microsoft describes this group for work and school accounts and only there counts some features, such as 3D Maps and map charts, as optional [4]. Undo removes the value.

## When not to use it
If you insert online pictures, videos or maps, or get add-ins from the Office Store.

## Sources
1. https://learn.microsoft.com/en-us/microsoft-365-apps/privacy/manage-privacy-controls
2. https://learn.microsoft.com/en-us/microsoft-365-apps/privacy/optional-connected-experiences
3. https://learn.microsoft.com/en-us/microsoft-365-apps/privacy/products-versions-privacy-controls
4. https://learn.microsoft.com/en-us/microsoft-365-apps/privacy/connected-experiences
