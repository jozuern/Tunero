# Klassisches Rechtsklickmenü

## Zusammenfassung
Bringt das vollständige Rechtsklickmenü im Stil von Windows 10 in den Datei-Explorer zurück, ohne „Weitere Optionen anzeigen“. Wirkt auch beim neuen Menü aus den Updates vom Herbst 2026.

## So funktioniert es
Windows 11 zeigt ein verkürztes Rechtsklickmenü. Zwei leere InprocServer32-Einträge in deinem Benutzerprofil überschreiben den systemweiten Eintrag dieses Menüs, und der Datei-Explorer fällt auf das klassische zurück. Bis Oktober 2026 reichte der erste Eintrag, {86ca1aa0-34aa-4e8b-a509-50c905bae2a2}. Dann brachte das Update KB5127936 ein neues, anpassbares Menü [1], und auf PCs mit diesem Menü wirkte der erste Eintrag allein nicht mehr [3][4]. Seitdem braucht es einen zweiten, {51668040-5e31-4023-bbe3-149163bd80f1} [2][3][4]. Tunero setzt beide. Beide sind von Microsoft nicht dokumentiert, bekannt sind sie aus Anleitungen und Tools. Rückgängig entfernt die Einträge, die die App angelegt hat, und lässt Schlüssel stehen, die vorher schon da waren. Melde dich ab und wieder an (oder starte den Datei-Explorer neu), damit es wirkt.

## Warum es helfen kann
Du erreichst alle Menüeinträge schneller, zum Beispiel die von Packprogrammen.

## Belege
Zwei Autoren haben beide Einträge selbst getestet und zeigen Bilder vom Ergebnis: mit Build 26300.9818 und KB5127936 [2] und mit Build 26300.9974 nach dem November-Update KB5132061 [3]. Nutzer von WinUtil und Winhance bestätigen das [4][5], und Wintoys hat seine eigene Option im November 2026 an das neue Menü angepasst [6]. Der erste Eintrag hat auch unseren eigenen Test in einer virtuellen Maschine bestanden, bevor das neue Menü kam. Kein Effekt auf die Leistung.

## Nachteile & Risiken
Es ist eine reine Bedienungsänderung. Das neue Menü lässt sich in den Einstellungen anpassen [1], aber nur, solange es aktiv ist. Weil die Einträge undokumentiert sind, kann ein späteres Windows-Update sie wieder ignorieren, so wie im Oktober 2026.

## Wann du es nicht nutzen solltest
Wenn dir das neue Menü gefällt. Brauchst du das klassische nur ab und zu, halte beim Rechtsklick die Umschalttaste gedrückt [1][2].

## Quellen
1. https://support.microsoft.com/de-de/servicing/os/windows-11/2026/10/kb5127936-windows-11-25h2-26h2-update
2. https://offtheclocklabs.com/blog/windows-11-old-right-click-menu/
3. https://pureinfotech.com/bring-back-classic-context-menu-windows-11/
4. https://github.com/ChrisTitusTech/winutil/issues/5239
5. https://github.com/memstechtips/Winhance/issues/821
6. https://bogdan-patraucean.github.io/about/wintoys/changelog.html
