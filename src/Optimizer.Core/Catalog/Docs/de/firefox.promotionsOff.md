# Mozilla Firefox: keine Tipps und Eigenwerbung

## Zusammenfassung
Firefox empfiehlt keine Erweiterungen und Funktionen mehr, zeigt keine Begrüßung und keine Firefox-Tipps in der Adressleiste und blendet in den Einstellungen „More from Mozilla“ aus.

## So funktioniert es
Firefox zeigt Hinweise, die nichts mit der geöffneten Webseite zu tun haben: Empfehlungen für Erweiterungen und Funktionen, Vorschläge in der Adressleiste, Begrüßungen für neue Profile und Infos zu anderen Produkten von Mozilla [1]. Die Richtlinie UserMessaging schaltet jede Art einzeln ab. Tunero schaltet ExtensionRecommendations, FeatureRecommendations, UrlbarInterventions und MoreFromMozilla aus, SkipOnboarding ein und sperrt die Auswahl [1]. Die Richtlinie gibt es seit Firefox 75, den Teil für „More from Mozilla“ seit Firefox 98 [1]. Firefox wendet seine Richtlinien beim Start an [2]. Starte den Browser danach also neu.

## Warum es helfen kann
Weniger Einblendungen und Hinweise beim Surfen. Framerate und Latenz ändern sich nicht.

## Belege
Mozilla beschreibt die Richtlinie [1].

## Nachteile & Risiken
Firefox weist dich nicht mehr auf neue Funktionen oder passende Erweiterungen hin. Der Bereich „Firefox Labs“ zum Ausprobieren neuer Funktionen bleibt. Weil es eine Richtlinie ist, zeigt Firefox in den Einstellungen an, dass es von deiner Organisation verwaltet wird, und die passenden Schalter sind gesperrt. Rückgängig entfernt die Richtlinie wieder.

## Wann du es nicht nutzen solltest
Wenn du die Tipps von Firefox zu neuen Funktionen magst.

## Quellen
1. https://firefox-admin-docs.mozilla.org/reference/policies/usermessaging/
2. https://source.firefox.dev/docs/browser/components/enterprisepolicies/docs/index.html
