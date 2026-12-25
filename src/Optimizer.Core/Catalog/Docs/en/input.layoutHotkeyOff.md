# No keyboard layout switch with Alt+Shift

## Summary
Alt+Shift and Ctrl+Shift no longer switch the keyboard language or layout, for example by accident in a game. Windows+Space keeps working.

## How it works
If you have more than one keyboard language or layout, Windows switches between them with left Alt+Shift by default [2][3]. Microsoft describes the registry key behind this, HKCU\Keyboard Layout\Toggle, with "1" for Alt+Shift, "2" for Ctrl+Shift and "3" for no shortcut [1], and names the value Hotkey for it [2]. Current Windows also has the values "Language Hotkey" and "Layout Hotkey", one for the language and one for the layout. Microsoft does not document these two names; they are known from guides [3][4]. The app sets all three to 3. Windows has to read the key again before the change applies [1]. The app asks Windows to do that, so you do not have to sign out.

## Why it can help
Many games use Shift and Alt, for example to run or walk. With two layouts installed, pressing both together can switch the layout in the middle of a game, and keys such as Y and Z or the special characters are suddenly elsewhere.

## Evidence
Microsoft documents the key and the meaning of 3 [1][2]. One guide names all three values used here [3], a second one two of them [4]. In our test on Windows 11 26H2 with two languages, Alt+Shift stopped switching at once and still did nothing after a restart, while Windows+Space went on switching. No effect on frame rate or latency.

## Trade-offs & risks
You can no longer switch with Alt+Shift or Ctrl+Shift. Use Windows+Space or the language icon in the taskbar instead.

## When not to use it
If you switch between languages with Alt+Shift, or if you have only one keyboard layout: then there is nothing to switch. If you never need the second layout, removing it in Settings is the simpler way.

## Sources
1. https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-systemparametersinfow
2. https://learn.microsoft.com/en-us/previous-versions/windows/it-pro/windows-2000-server/cc976564(v=technet.10)
3. https://www.needsomefun.net/windows-11-keyboard-language-keeps-changing-how-to-fix-it/
4. https://techlasi.com/savvy/how-to-disable-or-change-altshift-language-shortcut-in-windows/
