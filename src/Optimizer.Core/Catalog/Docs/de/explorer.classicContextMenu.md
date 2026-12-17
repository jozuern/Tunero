# Klassisches Rechtsklickmenü

## Zusammenfassung
Bringt das vollständige Rechtsklickmenü im Stil von Windows 10 zurück in den Datei-Explorer, ohne den Umweg über „Weitere Optionen anzeigen“.

## So funktioniert es
Ein leerer InprocServer32-Eintrag für die CLSID des neuen Explorer-Menüs in deinem Benutzerprofil überschreibt den systemweiten Registry-Eintrag, und der Explorer fällt auf das klassische Menü zurück. Microsoft dokumentiert das nicht, der Trick ist aus Community-Tools bekannt [1]. Rückgängig entfernt die Einträge, die die App angelegt hat, und lässt Schlüssel stehen, die vorher schon da waren. Melde dich ab und wieder an (oder starte den Explorer neu), damit es wirkt.

## Warum es helfen kann
Du erreichst alle Menüeinträge schneller, zum Beispiel die von Packprogrammen.

## Belege
Kein Effekt auf die Leistung.

## Nachteile & Risiken
Es ist eine reine Bedienungsänderung. Weil sie undokumentiert ist, ignoriert ein künftiges Windows-Update sie womöglich.

## Wann du es nicht nutzen solltest
Wenn dir das neue Menü gefällt, behalte es.

## Quellen
1. https://github.com/ChrisTitusTech/winutil
