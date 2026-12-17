# Datei-Explorer: keine Hinweise von Synchronisierungsanbietern

## Zusammenfassung
Blendet Infos und Vorschläge von Synchronisierungsanbietern (Cloudspeicher-Apps) im Explorer aus, genau wie das Kästchen „Benachrichtigungen des Synchronisierungsanbieters anzeigen“.

## So funktioniert es
Seit Windows 11 Build 22572.100 kann der Explorer Benachrichtigungen von Synchronisierungsanbietern mit Infos und Vorschlägen anzeigen [1]. Das Kästchen „Benachrichtigungen des Synchronisierungsanbieters anzeigen“ findest du in den Ordneroptionen auf der Registerkarte Ansicht [1]. Die App setzt ShowSyncProviderNotifications auf 0. Microsoft dokumentiert den Registry-Wert hinter dem Schalter nicht, aber die Anleitung [1] zeigt, was der Schalter schreibt. Auf einer echten Windows-11-Installation (26H2) haben wir geprüft: Die Änderung wirkt, und Rückgängig stellt den alten Zustand wieder her.

## Warum es helfen kann
Keine Vorschläge zu neuen Funktionen mehr über deinen Ordnern.

## Belege
Reine Geschmackssache, ohne Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
Keine bekannt. Das Kästchen steuert nur diese Hinweise.

## Wann du es nicht nutzen solltest
Wenn du diese Hinweise sehen willst.

## Quellen
1. https://www.elevenforum.com/t/enable-or-disable-sync-provider-notifications-in-file-explorer-in-windows-11.5200/
