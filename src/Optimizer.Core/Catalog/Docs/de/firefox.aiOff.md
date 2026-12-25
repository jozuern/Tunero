# Mozilla Firefox: KI-Funktionen aus

## Zusammenfassung
Sperrt die KI-Funktionen, die Mozilla für Firefox aufführt, etwa den Chatbot in der Seitenleiste, KI-Linkvorschauen und Vorschläge für Tabgruppen. Auch die Seitenübersetzung fällt weg.

## So funktioniert es
Die Richtlinie AIControls legt für jede KI-Funktion fest, ob sie verfügbar oder gesperrt ist. Der Schlüssel Default darin gilt für alle aufgeführten Funktionen ohne eigene Einstellung [1]. Tunero setzt Default auf „blocked“ und sperrt die Auswahl. Das betrifft den Chatbot in der Seitenleiste, die Übersetzung von Webseiten, erzeugte Bildbeschreibungen in PDFs, Vorschläge für Tabgruppen, Kernpunkte in Linkvorschauen, Smart Window, Spracherkennung und ab Firefox 162 eigene Widgets [1]. Firefox kennt die Richtlinie seit Version 149.0.2 und ESR 153 [1], ältere Versionen haben sie nicht. Firefox liest seine Richtlinien aus Software\Policies\Mozilla\Firefox in der Registry [1] und wendet sie beim Start an [2]. Starte den Browser danach also neu.

## Warum es helfen kann
Die gesperrten Funktionen tauchen nicht mehr auf, und Firefox löscht Modelle, die es für KI auf deinem Gerät schon geladen hat [1]. Das macht Speicherplatz frei. Framerate und Latenz ändern sich nicht.

## Belege
Mozilla beschreibt die Richtlinie [1].

## Nachteile & Risiken
Auch die Seitenübersetzung gehört zu den gesperrten Funktionen: Firefox übersetzt dir keine Webseiten mehr. Weil es eine Richtlinie ist, zeigt Firefox in den Einstellungen an, dass es von deiner Organisation verwaltet wird, und die passenden Schalter sind gesperrt. Rückgängig entfernt die Richtlinie wieder.

## Wann du es nicht nutzen solltest
Wenn du Webseiten in Firefox übersetzt oder den Chatbot in der Seitenleiste nutzt.

## Quellen
1. https://firefox-admin-docs.mozilla.org/reference/policies/aicontrols/
2. https://source.firefox.dev/docs/browser/components/enterprisepolicies/docs/index.html
