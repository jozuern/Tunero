# Kein Wechsel des Tastaturlayouts mit Alt+Umschalt

## Zusammenfassung
Alt+Umschalt und Strg+Umschalt wechseln nicht mehr Sprache oder Layout der Tastatur, etwa aus Versehen im Spiel. Windows+Leertaste funktioniert weiter.

## So funktioniert es
Hast du mehr als eine Tastatursprache oder mehr als ein Layout, wechselt Windows ab Werk mit Alt links+Umschalt dazwischen [2][3]. Microsoft beschreibt den Registry-Schlüssel dahinter, HKCU\Keyboard Layout\Toggle: „1“ steht für Alt+Umschalt, „2“ für Strg+Umschalt und „3“ für keine Tastenkombination [1]. Als Namen nennt Microsoft dafür den Wert Hotkey [2]. Aktuelle Windows-Versionen kennen außerdem „Language Hotkey“ für die Sprache und „Layout Hotkey“ für das Layout. Diese beiden Namen sind von Microsoft nicht dokumentiert, sie stammen aus Anleitungen [3][4]. Tunero setzt alle drei auf 3. Windows muss den Schlüssel neu einlesen, bevor die Änderung gilt [1]. Tunero fordert Windows dazu auf, du musst dich also nicht abmelden.

## Warum es helfen kann
Viele Spiele nutzen Umschalt und Alt, etwa zum Rennen oder Gehen. Sind zwei Layouts installiert, kann gleichzeitiges Drücken mitten im Spiel das Layout wechseln, und Tasten wie Y und Z oder die Sonderzeichen liegen plötzlich woanders.

## Belege
Microsoft beschreibt den Schlüssel und die Bedeutung der 3 [1][2]. Eine Anleitung nennt alle drei hier genutzten Werte [3], eine zweite zwei davon [4]. In unserem Test unter Windows 11 26H2 mit zwei Sprachen wechselte Alt+Umschalt sofort nicht mehr, auch nicht nach einem Neustart. Windows+Leertaste wechselte weiter. Kein Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
Mit Alt+Umschalt oder Strg+Umschalt kannst du nicht mehr wechseln. Nimm stattdessen Windows+Leertaste oder das Sprachsymbol in der Taskleiste.

## Wann du es nicht nutzen solltest
Wenn du mit Alt+Umschalt zwischen Sprachen wechselst oder nur ein Tastaturlayout hast: Dann gibt es nichts umzuschalten. Brauchst du das zweite Layout nie, ist es einfacher, es in den Einstellungen zu entfernen.

## Quellen
1. https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-systemparametersinfow
2. https://learn.microsoft.com/en-us/previous-versions/windows/it-pro/windows-2000-server/cc976564(v=technet.10)
3. https://www.needsomefun.net/windows-11-keyboard-language-keeps-changing-how-to-fix-it/
4. https://techlasi.com/savvy/how-to-disable-or-change-altshift-language-shortcut-in-windows/
