# Ausschlüsse von Microsoft Defender

## Zusammenfassung
::: status Ok
In Microsoft Defender ist keiner der riskantesten Ausschlüsse gesetzt, die Microsoft nennt.
:::
::: status Unknown,Unsupported,Info
::: if notElevated
Windows zeigt die Ausschlüsse von Microsoft Defender nur Administratoren. Starte Tunero als Administrator und scanne noch einmal.
:::
::: ifnot notElevated
Tunero konnte die Ausschlüsse von Microsoft Defender nicht lesen. Windows-Sicherheit listet sie unter Viren- & Bedrohungsschutz > Einstellungen verwalten.
:::
:::
::: status Problem
Microsoft Defender soll Orte oder Dateitypen überspringen, die Schadsoftware gern nutzt. Microsoft rät von diesen Ausschlüssen ab.
:::

## Warum das wichtig ist
Ein Ausschluss ist ein blinder Fleck: Defender sieht sich nicht an, was darin liegt, und Windows-Sicherheit meldet trotzdem, dass der PC geschützt ist. Anleitungen für Spiele, Mods und Cracks raten dazu, und Schadsoftware trägt sich selbst einen ein. Microsoft listet auf, was niemand ausschließen sollte, auch wenn man den Dateien vertraut, darunter das ganze Laufwerk C:, die temporären Ordner, Programme (.exe) und PowerShell [1].

Ein Eintrag aus dieser Liste beweist keine Schadsoftware. Er heißt, dass Defender dort keine finden würde.

## Wie wir es erkennen
Wir lesen die Ausschlüsse aus den Einstellungen von Microsoft Defender selbst [2] und vergleichen sie mit dem Windows-Teil der Liste von Microsoft. Ein Ordner, der einen der gelisteten Ordner enthält, zählt auch, ebenso ein ganzes Laufwerk. Den Ordner eines einzelnen Spiels oder Programms zählen wir nur unter „Andere Ausschlüsse“: Auch davon rät Microsoft ab [1], als Problem zählen wir ihn aber nicht, weil viele Spiele danach fragen. Windows zeigt die Ausschlüsse nur Administratoren. Solange ein anderes Virenschutzprogramm den PC schützt, gibt es kein Ergebnis, denn dann bewirken die Ausschlüsse von Defender nichts.

## So behebst du es
::: status Ok,Unknown,Unsupported,Info
Nichts zu tun.
:::
::: status Problem
1. Öffne Windows-Sicherheit > Viren- & Bedrohungsschutz > Einstellungen verwalten, scrolle zu **Ausschlüsse** und wähle **Ausschlüsse hinzufügen oder entfernen**.
2. Entferne die Einträge, die Tunero auflistet. Braucht ein Spiel oder Programm einen, dann schließe nur die einzelne Datei mit ihrem vollen Pfad aus. Von ganzen Programmordnern rät Microsoft ebenfalls ab [1].
3. Geh zurück und starte eine vollständige Überprüfung: Die ausgeschlossenen Orte hat Defender seit dem Ausschluss nicht mehr angesehen.

Kommt ein Eintrag von selbst zurück, oder steht dort auf deinem eigenen PC, dass dein Administrator ihn verwaltet, dann setzt ihn ein Programm. Starte in dem Fall über die Scanoptionen eine Überprüfung mit Microsoft Defender Offline.
:::

## So prüfst du die Behebung
Scanne noch einmal. Die Einträge sollten weg sein.

## Quellen
1. https://learn.microsoft.com/en-us/defender-endpoint/defender-endpoint-exclusions-common-mistakes
2. https://learn.microsoft.com/en-us/previous-versions/windows/desktop/defender/msft-mppreference
