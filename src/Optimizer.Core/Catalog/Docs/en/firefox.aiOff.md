# Mozilla Firefox: AI features off

## Summary
Blocks the AI features Mozilla lists in Firefox, such as the chatbot in the sidebar, AI link previews and tab group suggestions. AI page translation goes too.

## How it works
The policy AIControls decides for each AI feature whether it is available or blocked. Its key Default sets the state of every listed feature that has no setting of its own [1]. The app sets Default to "blocked" and locks it. That covers the chatbot in the sidebar, page translation, generated descriptions for images in PDFs, suggestions for tab groups, key points in link previews, Smart Window, speech recognition and, from Firefox 162, custom widgets [1]. Firefox knows the policy since version 149.0.2 and ESR 153 [1]; older versions do not have it. Firefox reads its policies from Software\Policies\Mozilla\Firefox in the registry [1] and applies them when it starts [2], so restart it afterwards.

## Why it can help
You no longer see the blocked features, and Firefox removes models it already downloaded for AI on your device [1]. That frees disk space. It changes neither frame rate nor latency.

## Evidence
A policy documented by Mozilla [1].

## Trade-offs & risks
Page translation is one of the blocked features, so Firefox no longer translates web pages for you. Because this is a policy, Firefox shows in its settings that it is managed by your organization, and the matching switches are locked. Undo removes the policy.

## When not to use it
If you translate web pages in Firefox or use the chatbot in the sidebar.

## Sources
1. https://firefox-admin-docs.mozilla.org/reference/policies/aicontrols/
2. https://source.firefox.dev/docs/browser/components/enterprisepolicies/docs/index.html
