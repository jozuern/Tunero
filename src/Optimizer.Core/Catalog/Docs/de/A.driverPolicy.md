# Treiber, die Windows nicht laden lässt
::: status Ok,Unknown,Unsupported
# Blockierte Treiber
:::

## Zusammenfassung
::: variant blocked
::: status Problem
::: if one
Windows blockiert diesen alten Treiber: {{names}}. Was ihn braucht, funktioniert nicht mehr. Suche nach einer neueren Version.
:::
::: ifnot one
Windows blockiert {{drivers}} alte Treiber: {{names}}. Was sie braucht, funktioniert nicht mehr. Suche nach neueren Versionen.
:::
:::
:::
::: variant vulnerable
::: if one
Windows hat diesen Treiber wegen einer bekannten Sicherheitslücke blockiert: {{names}}. Aktualisiere oder entferne das Programm, zu dem er gehört.
:::
::: ifnot one
Windows hat {{drivers}} Treiber mit bekannter Sicherheitslücke blockiert: {{names}}. Aktualisiere oder entferne die Programme, zu denen sie gehören.
:::
:::
::: variant later
::: if one
Dieser alte Treiber lädt noch, aber Windows wird ihn später blockieren: {{names}}. Suche jetzt nach einer neueren Version.
:::
::: ifnot one
{{drivers}} alte Treiber laden noch, aber Windows wird sie später blockieren: {{names}}. Suche jetzt nach neueren Versionen.
:::
:::
::: variant default
::: status Ok
Windows hat in den letzten 30 Tagen keinen Treiber notiert, den es blockiert oder blockieren wird.
:::
::: status Unknown,Info,Unsupported,Problem
Wir konnten das Protokoll von Windows über Treiber nicht lesen und wissen deshalb nicht, ob es einen blockiert. Scanne noch einmal.
:::
:::

## Warum das wichtig ist
Ein Treiber arbeitet im Kern von Windows und darf dort alles.
::: variant blocked,later,default
Seit 2026 vertraut Windows 11 nur noch Treibern, die Microsoft zertifiziert hat (WHCP), und einer Liste bekannter älterer [1]. Zuerst notiert Windows die anderen nur. Nach mindestens 30 Tagen, 250 Stunden Nutzung und drei Neustarts ohne einen solchen Treiber beginnt es, sie zu blockieren [1]. Der Treiber für ein altes Lenkrad, eine Capture-Karte oder eine Lüftersteuerung lädt dann nicht mehr, und das Gerät oder Programm funktioniert nicht mehr, ohne zu sagen, warum.
:::
::: variant vulnerable
Über Treiber mit einer bekannten Lücke kommen Angreifer in den Kern von Windows. Microsoft führt eine Liste davon, und was darauf steht, lädt Windows nicht [2][3]. Das Programm, zu dem der Treiber gehört, funktioniert dann nur zum Teil oder gar nicht.
:::

## Wie wir es erkennen
Wir lesen die Ereignisse 3076 (würde blockiert) und 3077 (blockiert) der letzten 30 Tage aus dem CodeIntegrity-Protokoll und behalten die der Windows-Treiberrichtlinie [1] und der Liste angreifbarer Treiber [2][3]. Regeln einer Firma oder von Smart App Control lassen wir weg. Kein Eintrag heißt, dass Windows keinen notiert hat, nicht, dass jeder Treiber auf diesem PC neu ist.

## So behebst du es
::: variant blocked,later
1. Öffne Einstellungen > Windows Update > **Erweiterte Optionen** > **Optionale Updates** und suche dort nach einem neueren Treiber [1].
1. Gibt es keinen, sieh auf der Seite des Herstellers von Gerät oder Programm nach oder frag dort, ob es eine von Microsoft zertifizierte Version (WHCP) gibt [1].
1. Nutzt du das Gerät oder Programm nicht mehr, deinstalliere es: Dann verschwindet auch der Treiber.
1. Schalte die Richtlinie nicht ab. Microsoft warnt, dass der PC dadurch unsicherer wird [1].
:::
::: variant vulnerable
1. Aktualisiere das Programm, zu dem der Treiber gehört. Der Hersteller kann sagen, welche Version ohne den alten Treiber auskommt [2].
1. Gibt es keine neuere Version, deinstalliere das Programm. Schalte den Schutz dafür nicht ab.
:::
::: variant default
Nichts zu tun.
:::

## So prüfst du die Behebung
Starte den PC neu und den Scan danach erneut. Alte Einträge bleiben 30 Tage aufgelistet: Das Datum darf nicht weiterwandern.

## Quellen
1. https://support.microsoft.com/en-us/windows/hardware/drivers/the-windows-driver-policy
2. https://support.microsoft.com/en-us/help/5094459
3. https://learn.microsoft.com/en-us/windows/security/application-security/application-control/app-control-for-business/operations/inbox-appcontrol-policies
