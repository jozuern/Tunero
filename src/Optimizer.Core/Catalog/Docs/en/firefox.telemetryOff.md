# Mozilla Firefox: telemetry and studies off

## Summary
Stops Firefox from collecting and sending usage data (telemetry) and from running Mozilla's studies in your browser.

## How it works
DisableTelemetry set to on stops Firefox from collecting and uploading telemetry and blocks the page about:telemetry [1]. Since version 83, Firefox then no longer stores telemetry data locally either [1]. DisableFirefoxStudies set to on stops Firefox from running studies and turns off its recommendations for add-ons and features [2]. Both policies exist since Firefox 60 [1][2]. Firefox applies its policies when it starts [4], so restart it afterwards.

## Why it can help
Less data about how you use the browser leaves your PC, and no study changes how your Firefox behaves. It is a privacy setting and changes neither frame rate nor latency.

## Evidence
Policies documented by Mozilla [1][2].

## Trade-offs & risks
Mozilla recommends leaving telemetry on, because it uses the data to improve Firefox [1]. Crash reports are not covered: Mozilla offers a policy for them only in Firefox Enterprise [3]. Because these are policies, Firefox shows in its settings that it is managed by your organization, and the matching switches are locked. Undo removes them.

## When not to use it
If you want to help Mozilla with usage data or take part in its studies.

## Sources
1. https://firefox-admin-docs.mozilla.org/reference/policies/disabletelemetry/
2. https://firefox-admin-docs.mozilla.org/reference/policies/disablefirefoxstudies/
3. https://firefox-admin-docs.mozilla.org/reference/policies/crashreportssubmit/
4. https://source.firefox.dev/docs/browser/components/enterprisepolicies/docs/index.html
