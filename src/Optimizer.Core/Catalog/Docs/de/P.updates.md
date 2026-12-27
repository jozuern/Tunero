# Windows-Updates

## Zusammenfassung
::: status Ok
Windows hat in den letzten Wochen ein Update installiert, und die Updates sind nicht pausiert.
:::
::: status Unknown,Unsupported
Tunero konnte nicht lesen, wann Windows zuletzt aktualisiert wurde. Sieh in Einstellungen > Windows Update nach.
:::
::: status Problem,Info
::: variant pausedLong
Updates sind bis {{until}} pausiert. Windows selbst erlaubt höchstens 35 Tage, das hat also ein Tool oder Skript gesetzt.
:::
::: variant paused
Updates sind bis {{until}} pausiert. Danach installiert Windows sie wieder von selbst.
:::
::: variant old
Windows hat seit {{days}} Tagen kein Update installiert. Microsoft veröffentlicht jeden Monat eines.
:::
::: variant default
Windows hat seit einer Weile kein Update installiert.
:::
:::

## Warum das wichtig ist
Am zweiten Dienstag jedes Monats veröffentlicht Microsoft ein Update, das Sicherheitslücken schließt. Jedes enthält alle früheren [1], ein PC, der einen Monat auslässt, holt also mit dem nächsten auf. Ohne sie bleiben Lücken offen, über die jeder nachlesen kann.
::: status Problem,Info
::: variant old
Nach 45 Tagen fehlt eines dieser Updates, nach 90 Tagen fehlen zwei oder mehr. Die üblichen Gründe: ein Update, das jedes Mal scheitert, zu wenig freier Speicher, eine Einstellung, die ein anderes Tool hinterlassen hat, oder ein PC, der lange aus war.
:::
::: variant paused
Eine Pause ist eine Einstellung von Windows, und für ein paar Wochen ist daran nichts falsch.
:::
::: variant pausedLong
Windows bietet höchstens 35 Tage Pause an [2]. Ein späteres Datum hält Sicherheitsupdates so lange fern.
:::
:::

## Wie wir es erkennen
Wir lesen aus der Liste der installierten Updatepakete, wann Windows sein neuestes kumulatives Update installiert hat, und bis wann Updates pausiert sind. Ein Windows, das nach diesem Datum installiert wurde, zählt ab seiner Installation. Das Datum „zuletzt installiert“ von Windows selbst nutzen wir nicht, denn dort zählen auch die täglichen Definitionen von Microsoft Defender. Gesucht oder heruntergeladen wird nichts.
::: if managed
Diesen PC verwaltet eine Organisation, und die kann selbst entscheiden, wann Updates kommen. Deshalb ist das ein Hinweis und kein Problem.
:::

## So behebst du es
::: status Ok,Unknown,Unsupported
Nichts zu tun.
:::
::: status Problem,Info
::: variant paused,pausedLong
1. Öffne Einstellungen > Windows Update und setze die Updates fort.
2. Lass Windows installieren, was es findet, und starte den PC neu.
:::
::: variant old,default
::: if until
Updates sind außerdem bis {{until}} pausiert. Setze sie zuerst unter Einstellungen > Windows Update fort, sonst wird bis dahin nichts installiert.
:::
1. Öffne Einstellungen > Windows Update und wähle **Nach Updates suchen**. War der PC lange aus, reicht das.
2. Steht dort, dass deine Organisation die Updates verwaltet, obwohl das dein eigener PC ist, dann sieh nach, ob dieser Scan das Ergebnis „Was andere Tools hinterlassen haben“ zeigt. Es nennt die Einstellung und kann sie zurücksetzen.
3. Scheitert ein Update jedes Mal, dann schaffe Platz auf dem Windows-Laufwerk und nutze **Windows Update reparieren** auf der Seite **Problem lösen** in Tunero.
4. Hilft das nicht, installiert Einstellungen > System > Wiederherstellung > „Probleme mit Windows Update beheben“ Windows neu, deine Dateien, Apps und Einstellungen bleiben erhalten [3]. Der Punkt fehlt, solange eine Richtlinie Updates verzögert, auch eine von Tunero [3].
:::
:::

## So prüfst du die Behebung
Starte den PC neu und scanne noch einmal. „Letztes Windows-Update“ sollte das heutige Datum zeigen.

## Quellen
1. https://learn.microsoft.com/en-us/windows/deployment/update/release-cycle
2. https://support.microsoft.com/windows/manage-updates-in-windows-643e9ea7-3cf6-7da6-a25c-95d4f7f099fe
3. https://support.microsoft.com/de-de/Windows/Deployment/Install-Upgrade/fix-issues-by-reinstalling-the-current-version-of-windows
