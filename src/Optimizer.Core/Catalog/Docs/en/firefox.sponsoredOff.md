# Mozilla Firefox: start page without sponsored content

## Summary
Removes sponsored shortcuts and sponsored stories from the start page of Firefox. Your own shortcuts, the search box and normal stories stay.

## How it works
Firefox Home, the start page of Firefox, can show sponsored shortcuts and sponsored stories between your own content. The policy FirefoxHome shows or hides each part of that page. The app sets SponsoredTopSites and SponsoredStories to off and Locked to on, exactly as in Mozilla's own example for removing sponsored content [1]. This also locks the "Support Firefox" switch, so you do not see a control that has no effect [1]. SponsoredTopSites works since Firefox 95, SponsoredStories since Firefox 141 and ESR 140.1 [1]. Firefox applies its policies when it starts [2], so restart it afterwards.

## Why it can help
The start page shows no paid entries. It changes neither frame rate nor latency.

## Evidence
A policy documented by Mozilla, with an example for exactly this purpose [1].

## Trade-offs & risks
Because this is a policy, Firefox shows in its settings that it is managed by your organization, and the switches for sponsored content are locked. Undo removes the policy. Suggestions in the address bar are a separate setting and stay as they are.

## When not to use it
If you want to support Firefox through sponsored content.

## Sources
1. https://firefox-admin-docs.mozilla.org/reference/policies/firefoxhome/
2. https://source.firefox.dev/docs/browser/components/enterprisepolicies/docs/index.html
