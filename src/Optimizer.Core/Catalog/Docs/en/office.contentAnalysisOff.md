# Microsoft Office: no Copilot and no content analysis

## Summary
Turns off Office features that analyze your content online. That removes Copilot in Word, Excel, PowerPoint, Outlook and OneNote, but also Designer, dictation and the translator. Preview.

## How it works
Office calls features that send your content to online services for suggestions "connected experiences that analyze your content" [1][3]. The policy value usercontentdisabled set to 2 turns this group off [1]. According to Microsoft, Copilot features are then no longer available in the current versions of Excel, OneNote, Outlook, PowerPoint and Word [2]. The value applies to your Windows account. Close the Office apps and open them again afterwards. It covers the desktop apps of Microsoft 365 subscriptions, including Personal, and the retail versions of Office 2024 [5].

## Why it can help
Office no longer sends the content of your documents to these features, and Copilot is gone from all five apps at once. It changes neither frame rate nor latency.

## Evidence
Microsoft documents the registry value [1] and its effect on Copilot [2]. The pages are written for companies; the effect on a home PC has not been tested yet, so this is a preview.

## Trade-offs & risks
Many other features go too, among them PowerPoint Designer, dictation, transcription, the translator, automatic alt text and suggested replies in Outlook. The basic spelling and grammar check stays [3]. If you only want Copilot gone, turn it off in each app instead: **File > Options > Copilot** in Word, Excel, PowerPoint and OneNote, **Settings > Copilot** in the new Outlook [4]. The classic Outlook for Windows has no such switch yet [4]. Everything else then keeps working.

## When not to use it
If you use dictation, the translator, Designer or Copilot, or if your company manages Office on this PC.

## Sources
1. https://learn.microsoft.com/en-us/microsoft-365-apps/privacy/manage-privacy-controls
2. https://learn.microsoft.com/en-us/copilot/plan/microsoft-365-copilot-privacy
3. https://learn.microsoft.com/en-us/microsoft-365-apps/privacy/connected-experiences
4. https://support.microsoft.com/en-us/privacy/turn-off-copilot-in-microsoft-365-apps
5. https://learn.microsoft.com/en-us/microsoft-365-apps/privacy/products-versions-privacy-controls
