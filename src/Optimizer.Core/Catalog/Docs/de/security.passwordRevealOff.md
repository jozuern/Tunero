# Keine Schaltfläche zum Anzeigen von Kennwörtern

## Zusammenfassung
Entfernt die Augen-Schaltfläche, die ein getipptes Kennwort in Windows-Kennwortfeldern anzeigt. Pro, Enterprise und Education.

## So funktioniert es
Mit der Richtlinie DisablePasswordReveal = 1 erscheint die Schaltfläche zum Anzeigen nicht mehr, nachdem du ein Kennwort eingegeben hast [1].

## Warum es helfen kann
Wer an deinem PC sitzt, kann sich ein getipptes, aber noch nicht bestätigtes Kennwort nicht anzeigen lassen.

## Belege
Microsoft beschreibt die Richtlinie [1]. Sie hat keinen Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
Ein langes Kennwort kannst du vor dem Absenden nicht kontrollieren.

## Wann du es nicht nutzen solltest
Wenn du getippte Kennwörter oft mit der Augen-Schaltfläche prüfst.

## Quellen
1. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-credentialsui
