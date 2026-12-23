# Kein Bildschirm „Einrichtung abschließen“

## Zusammenfassung
Schaltet „Vorschläge, wie ich Windows optimal nutzen und die Einrichtung dieses Geräts abschließen kann“ ab, den Einrichtungsbildschirm bei der Anmeldung.

## So funktioniert es
Der Bildschirm „Lass uns die Einrichtung deines Geräts abschließen“ kann bei der Anmeldung erscheinen und Vorschläge machen, wie du Windows optimal nutzt [1]. Er gehört zur Option „Vorschläge, wie ich Windows optimal nutzen und die Einrichtung dieses Geräts abschließen kann“ unter Einstellungen > System > Benachrichtigungen > Zusätzliche Einstellungen [1]. Die App setzt ScoobeSystemSettingEnabled auf 0. Microsoft dokumentiert den Registry-Wert hinter dem Schalter nicht, aber die Anleitung [1] zeigt, was der Schalter schreibt. Auf einer echten Windows-11-Installation (26H2) haben wir geprüft: Die Änderung wirkt, und Rückgängig stellt den alten Zustand wieder her.

## Warum es helfen kann
Kein Einrichtungsbildschirm mehr zwischen Anmeldung und Desktop.

## Belege
Reine Geschmackssache, ohne Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
Keine. Diese Dienste kannst du jederzeit in den Einstellungen einrichten.

## Wann du es nicht nutzen solltest
Wenn Windows dich an Einrichtungsschritte erinnern soll.

## Quellen
1. https://www.elevenforum.com/t/enable-or-disable-lets-finish-setting-up-your-device-in-windows-11.5205/
