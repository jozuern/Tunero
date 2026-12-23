# Widgets-Board aus

## Zusammenfassung
Soll nur das Widgets-Board und seinen Knopf in der Taskleiste abschalten. Vorschau: Microsofts Angaben zum Wert widersprechen sich, und kein Test hat die Wirkung bisher bestätigt. Ab Pro.

## So funktioniert es
Das Widgets-Board öffnest du über die Taskleiste, es zeigt Wetter, Nachrichten und andere Karten. Microsoft beschreibt eine Richtlinie DisableWidgetsBoard nur für dieses Board: Mit dem Wert 1 lässt es sich nicht mehr öffnen, und sein Knopf verschwindet aus der Taskleiste [1]. Diese 1 schreibt Tunero. Microsoft führt die Richtlinie für Windows Insider Preview und für Pro, Enterprise und Education auf [1]. Es gibt einen Widerspruch: Die Gruppenrichtlinienvorlage aus Windows 11 Build 26300 schreibt 0 statt 1, wenn du dieselbe Richtlinie einschaltest. In der Richtlinienliste desselben Builds steht dagegen 0 als Standard dieser Richtlinie, also Board erlaubt. Das passt zur Beschreibung und nicht zur Vorlage.

Der User Choice Protection Driver (UCPD) von Windows schützt den benachbarten Wert für alle Widgets, AllowNewsAndInterests: In einem VM-Test unter 26H2 Home ließ er sich nicht schreiben, solange der Treiber lief. Im Treiber von Build 26300 kommt der Name dieses neueren Werts nicht vor, das Schreiben sollte also klappen. Lehnt Windows es ab, sagt Tunero das, und es ändert sich nichts. Der Schalter unter **Einstellungen > Personalisierung > Taskleiste** funktioniert in jedem Fall.

## Warum es helfen kann
Das Board und sein Newsfeed gehen nicht mehr aus Versehen auf, etwa wenn die Maus den Knopf in der Taskleiste streift.

## Belege
Microsoft beschreibt die Richtlinie [1]. Keine veröffentlichte Messung zeigt einen Effekt auf FPS oder RAM, und ob der Wert in einem normalen Windows 11 wirkt, ist noch nicht getestet. Deshalb ist das eine Vorschau.

## Nachteile & Risiken
Kein Wetter und keine Nachrichten mehr in der Taskleiste. Richtet sich Windows nach der Vorlage und nicht nach der Beschreibung, bewirkt die Änderung nichts. Rückgängig entfernt den Wert wieder.

## Wann du es nicht nutzen solltest
Wenn du das Widgets-Board nutzt. Willst du alle Widgets abschalten, nimm stattdessen „Widgets aus“.

## Quellen
1. https://learn.microsoft.com/de-de/windows/client-management/mdm/policy-csp-newsandinterests
