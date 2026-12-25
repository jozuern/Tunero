# Energiesparen

## Zusammenfassung
Wann der Bildschirm ausgeht, wann der PC in den Energiesparmodus wechselt und was beim Drücken des Netzschalters und beim Zuklappen passiert, getrennt für Netz- und Akkubetrieb.

## So funktioniert es
Windows speichert diese Einstellungen im aktiven Energiesparplan: die Zeit ohne Eingabe, bis der Bildschirm ausgeht [1] und bis der PC in den Energiesparmodus wechselt [2], in Sekunden, mit 0 für nie, und je eine Aktion für den Netzschalter [3] und das Zuklappen [4]: nichts unternehmen, Energie sparen, Ruhezustand oder Herunterfahren. Tunero schreibt den gewählten Wert in den Plan, der gerade aktiv ist, für Netz- und Akkubetrieb getrennt. Es sind dieselben Einstellungen, die du in den Windows-Einstellungen unter System > Leistung findest (bei Laptops: Strom und Akku).

## Warum es helfen kann
Ein langer Download, ein Rendering oder ein Stream bricht nicht ab, weil der PC in den Energiesparmodus wechselt. Ein Bildschirm, der früh ausgeht, spart Strom und schont ein OLED-Panel.

## Belege
Dokumentierte Windows-Einstellungen [1][2][3][4]. Kein Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
Ein PC, der nie in den Energiesparmodus wechselt, braucht mehr Strom. Auf einem OLED-Bildschirm, der nie ausgeht, kann sich ein Bild einbrennen. Ein anderer Energiesparplan hat eigene Werte: Wähle sie nach einem Wechsel des Plans neu. Passiert beim Zuklappen nichts, läuft ein Laptop in der Tasche weiter und wird heiß.

## Wann du es nicht nutzen solltest
Wenn Zeiten und Tasten schon so sind, wie du sie willst.

## Quellen
1. https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/display-settings-display-idle-timeout
2. https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/sleep-settings-sleep-idle-timeout
3. https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/power-button-and-lid-settings-power-button-action
4. https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/power-button-and-lid-settings-lid-switch-close-action
