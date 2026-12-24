# Mozilla Firefox: Telemetrie und Studien aus

## Zusammenfassung
Firefox sammelt und sendet keine Nutzungsdaten (Telemetrie) mehr und führt keine Studien von Mozilla in deinem Browser aus.

## So funktioniert es
DisableTelemetry = 1 beendet das Sammeln und Hochladen von Telemetrie und sperrt die Seite about:telemetry [1]. Seit Version 83 speichert Firefox die Telemetriedaten dann auch lokal nicht mehr [1]. DisableFirefoxStudies = 1 verhindert, dass Firefox Studien ausführt, und schaltet Empfehlungen für Add-ons und Funktionen ab [2]. Beide Richtlinien gibt es seit Firefox 60 [1][2]. Firefox wendet seine Richtlinien beim Start an [4]. Starte den Browser danach also neu.

## Warum es helfen kann
Weniger Daten darüber, wie du den Browser nutzt, verlassen deinen PC, und keine Studie verändert, wie sich dein Firefox verhält. Eine reine Datenschutzeinstellung, Framerate und Latenz ändern sich nicht.

## Belege
Mozilla beschreibt beide Richtlinien [1][2].

## Nachteile & Risiken
Mozilla empfiehlt, die Telemetrie anzulassen, weil die Daten helfen, Firefox zu verbessern [1]. Absturzberichte sind nicht erfasst: Dafür bietet Mozilla nur in Firefox Enterprise eine Richtlinie an [3]. Weil es Richtlinien sind, zeigt Firefox in den Einstellungen an, dass es von deiner Organisation verwaltet wird, und die passenden Schalter sind gesperrt. Rückgängig entfernt die Richtlinien wieder.

## Wann du es nicht nutzen solltest
Wenn du Mozilla mit Nutzungsdaten helfen oder an Studien teilnehmen möchtest.

## Quellen
1. https://firefox-admin-docs.mozilla.org/reference/policies/disabletelemetry/
2. https://firefox-admin-docs.mozilla.org/reference/policies/disablefirefoxstudies/
3. https://firefox-admin-docs.mozilla.org/reference/policies/crashreportssubmit/
4. https://source.firefox.dev/docs/browser/components/enterprisepolicies/docs/index.html
