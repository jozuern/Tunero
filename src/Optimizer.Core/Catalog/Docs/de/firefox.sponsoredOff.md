# Mozilla Firefox: Startseite ohne gesponserte Inhalte

## Zusammenfassung
Entfernt gesponserte Verknüpfungen und gesponserte Artikel von der Firefox-Startseite. Deine eigenen Verknüpfungen, das Suchfeld und normale Artikel bleiben.

## So funktioniert es
Auf der Startseite von Firefox können zwischen deinen eigenen Inhalten gesponserte Verknüpfungen und gesponserte Artikel stehen. Die Richtlinie FirefoxHome blendet jeden Teil dieser Startseite ein oder aus. Tunero schaltet SponsoredTopSites und SponsoredStories aus und Locked ein, genau wie in Mozillas eigenem Beispiel zum Entfernen gesponserter Inhalte [1]. Damit ist auch der Schalter „Firefox unterstützen“ gesperrt, damit du keinen Schalter siehst, der nichts bewirkt [1]. SponsoredTopSites wirkt seit Firefox 95, SponsoredStories seit Firefox 141 und ESR 140.1 [1]. Firefox wendet seine Richtlinien beim Start an [2]. Starte den Browser danach also neu.

## Warum es helfen kann
Auf der Startseite stehen keine bezahlten Einträge mehr. Framerate und Latenz ändern sich nicht.

## Belege
Mozilla beschreibt die Richtlinie und zeigt ein Beispiel für genau diesen Zweck [1].

## Nachteile & Risiken
Weil es eine Richtlinie ist, zeigt Firefox in den Einstellungen an, dass es von deiner Organisation verwaltet wird, und die Schalter für gesponserte Inhalte sind gesperrt. Rückgängig entfernt die Richtlinie wieder. Vorschläge in der Adressleiste sind eine eigene Einstellung und bleiben, wie sie sind.

## Wann du es nicht nutzen solltest
Wenn du Firefox über gesponserte Inhalte unterstützen möchtest.

## Quellen
1. https://firefox-admin-docs.mozilla.org/reference/policies/firefoxhome/
2. https://source.firefox.dev/docs/browser/components/enterprisepolicies/docs/index.html
