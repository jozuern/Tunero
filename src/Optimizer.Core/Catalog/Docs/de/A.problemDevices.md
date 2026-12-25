# Geräte ohne funktionierenden Treiber
::: status Ok,Unknown,Unsupported
# Treiber der Geräte
:::

## Zusammenfassung
::: variant noDriver
::: status Problem,Info
::: if one
Ein Gerät hat keinen funktionierenden Treiber: {{names}}. Bis es einen hat, funktioniert es nicht oder nur teilweise.
:::
::: ifnot one
{{count}} Geräte haben keinen funktionierenden Treiber: {{names}}. Bis sie einen haben, funktionieren sie nicht oder nur teilweise.
:::
:::
:::
::: variant failed
::: status Problem,Info
::: if one
Windows meldet ein Problem mit einem Gerät: {{names}}. Es funktioniert nicht oder nur teilweise.
:::
::: ifnot one
Windows meldet Probleme mit {{count}} Geräten: {{names}}. Sie funktionieren nicht oder nur teilweise.
:::
:::
:::
::: variant default
::: status Ok
Jedes angeschlossene Gerät hat einen funktionierenden Treiber.
:::
::: status Unknown,Info,Unsupported,Problem
Wir konnten die Geräteliste nicht lesen und wissen deshalb nicht, ob jedes Gerät funktioniert. Scanne noch einmal.
:::
:::

## Warum das wichtig ist
Ohne Treiber weiß Windows nicht, wie es ein Gerät benutzen soll. Nach einer Neuinstallation trifft das oft Netzwerk, Bluetooth, Ton oder Teile des Mainboards, und der Geräte-Manager markiert sie mit einem gelben Zeichen.
::: if virtual
Eines der Geräte stammt von einem Programm und ist keine Hardware. Solche Reste schaden meist nicht.
:::

## Wie wir es erkennen
Wir fragen die Schnittstelle des Geräte-Managers nach dem Zustand jedes angeschlossenen Geräts und zeigen seinen Fehlercode [1]. Geräte, die du ausgeschaltet hast, die nicht angeschlossen sind oder auf einen Neustart warten, lassen wir weg. Grafik, Netzwerk, Bluetooth, Ton und Speicher zählen als Problem, alles andere als Hinweis.

## So behebst du es
::: variant noDriver,failed
1. Öffne Einstellungen > Windows Update, installiere alles und sieh dann unter **Erweiterte Optionen** > **Optionale Updates** nach Treibern.
::: if supportUrl
1. Installiere Chipsatz-, Netzwerk- und Tontreiber für dein Modell von der Seite des Herstellers: {{supportUrl}}
:::
::: ifnot supportUrl
1. Installiere Chipsatz-, Netzwerk- und Tontreiber für dein Modell von der Seite des Mainboard- oder PC-Herstellers.
:::
1. Öffne den Geräte-Manager (Rechtsklick auf Start), klick das Gerät mit dem gelben Zeichen rechts an und wähle **Treiber aktualisieren** [1]. Hat es keinen Namen, suche im Internet nach den Kennungen, die Tunero dazu anzeigt.
::: if stopped
1. Bei Code 43: Steck das Gerät ab oder schalte den PC ganz aus und versuche es dann erneut. Bleibt der Code, kann das Gerät defekt sein: Windows hat es angehalten, weil es ein Problem gemeldet hat [1].
:::
::: if blocked
1. Bei Code 48 oder 52 hilft nur ein neuerer Treiber vom Hersteller: Den alten lädt Windows nicht [1].
:::
1. Brauchst du das Gerät nicht, schalte es dort aus: Rechtsklick > **Gerät deaktivieren**. Dann steht es hier nicht mehr.
:::
::: variant default
Nichts zu tun.
:::

## So prüfst du die Behebung
Starte den Scan erneut. Das Gerät darf nicht mehr aufgelistet sein.

## Quellen
1. https://support.microsoft.com/en-us/topic/error-codes-in-device-manager-in-windows-524e9e89-4dee-8883-0afa-6bca0456324e
