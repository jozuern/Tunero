# Mozilla Firefox: no tips and promotions

## Summary
Firefox no longer recommends extensions and features, shows no welcome messages and no Firefox tips in the address bar, and hides "More from Mozilla" in its settings.

## How it works
Firefox shows messages that have nothing to do with the page you are viewing: recommendations for extensions and features, suggestions in the address bar, welcome messages for new profiles and information about other Mozilla products [1]. The policy UserMessaging turns each kind off separately. The app turns off ExtensionRecommendations, FeatureRecommendations, UrlbarInterventions and MoreFromMozilla, turns on SkipOnboarding and locks the choice [1]. The policy exists since Firefox 75, the part for "More from Mozilla" since Firefox 98 [1]. Firefox applies its policies when it starts [2], so restart it afterwards.

## Why it can help
Fewer pop-ups and hints while you browse. It changes neither frame rate nor latency.

## Evidence
A policy documented by Mozilla [1].

## Trade-offs & risks
Firefox no longer points out new features or suitable extensions. The "Firefox Labs" section for trying new features stays. Because this is a policy, Firefox shows in its settings that it is managed by your organization, and the matching switches are locked. Undo removes the policy.

## When not to use it
If you like Firefox's tips about new features.

## Sources
1. https://firefox-admin-docs.mozilla.org/reference/policies/usermessaging/
2. https://source.firefox.dev/docs/browser/components/enterprisepolicies/docs/index.html
