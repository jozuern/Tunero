# Auffällige Autostart-Einträge

## Zusammenfassung
::: status Ok
Kein Programm startet von einer Stelle oder mit einem Wert, den Windows selbst nicht nutzt.
:::
::: status Unknown,Unsupported
Tunero konnte die Stellen nicht lesen, von denen Programme starten.
:::
::: status Problem,Info
Etwas startet von einer Stelle, die normale Programme nicht nutzen. Das kann in Ordnung sein. Sieh dir jeden Eintrag einmal an und prüfe, ob du ihn kennst.
:::

## Warum das wichtig ist
Die meisten Programme starten von den üblichen Stellen, die der Task-Manager zeigt. Windows hat viele weitere: Werte bei der Anmeldung, Programme, die anstelle eines anderen laufen, Dateien, die in jedes Programm geladen werden [1]. Wenige Programme brauchen sie, und Schadsoftware mag sie, weil dort kaum jemand nachsieht. Auch Sicherheitsprogramme, Werkzeuge für Entwickler und Reste entfernter Programme nutzen sie. Ein Eintrag hier ist deshalb eine Frage und kein Urteil.

## Wie wir es erkennen
Wir lesen dieselben Stellen wie die Seite **Autostart** in Tunero und nehmen die Einträge, die sie als auffällig markiert: ein geänderter Wert bei der Anmeldung, ein Programm, das anstelle eines anderen startet, ein Befehl, der mit jeder Eingabeaufforderung läuft, eine nur für diesen Benutzer ersetzte Komponente, ein Skript, das an ein Ereignis gebunden ist. Programme bei der Anmeldung kommen dazu, wenn ihre Signatur beschädigt ist, die Datei also geändert wurde, nachdem ihr Hersteller sie signiert hat. Eine fehlende Signatur allein reicht nicht. Ein Programm von Microsoft anstelle eines anderen, etwa Process Explorer statt des Task-Managers, lassen wir weg.

## So behebst du es
::: status Ok,Unknown,Unsupported
Nichts zu tun.
:::
::: status Problem,Info
1. Öffne in Tunero die Seite **Autostart** und suche die Einträge aus dem Ergebnis, auch unter den erweiterten Stellen. Jeder zeigt seine Datei und wer sie signiert hat.
2. Kennst und nutzt du das Programm, dann behalte den Eintrag und wähle in Tunero **Dieses Ergebnis ignorieren**.
3. Kennst du es nicht, prüfe die Datei auf der Seite Autostart in Tunero mit VirusTotal und suche im Internet nach ihrem Namen.
4. Gehört er zu einem Programm, das du entfernt hast, oder kennt ihn niemand, dann schalte ihn dort ab oder lösche ihn. Starte den PC neu und sieh nach, ob alles geht.
5. Kommt er zurück, starte eine vollständige Überprüfung in Windows-Sicherheit.
:::

## So prüfst du die Behebung
Scanne noch einmal. Einträge, die du abgeschaltet oder gelöscht hast, sollten nicht mehr in der Liste stehen.

## Quellen
1. https://learn.microsoft.com/en-us/sysinternals/downloads/autoruns
