# Spielsound bleibt bei Sprachanrufen laut

## Zusammenfassung
Windows macht andere Töne, etwa dein Spiel, bei einem Anruf oder Sprachchat nicht mehr um 80 Prozent leiser.

## So funktioniert es
Auf der Registerkarte Kommunikation der Sound-Systemsteuerung legst du fest, was bei Anrufen passiert: andere Töne leiser stellen (standardmäßig um 80 Prozent), stummschalten oder nichts tun [1]. Tunero wählt „Nichts unternehmen“ und setzt dafür UserDuckingPreference auf 3. Microsoft beschreibt den Schalter [1], dokumentiert den Registry-Wert dahinter aber nicht. Tunero schreibt denselben Wert, den Windows beim Umlegen des Schalters speichert. Wir haben das auf einer echten Windows-11-Installation (26H2) geprüft: Die Änderung wirkt, und Rückgängig machen stellt den alten Zustand wieder her.

## Warum es helfen kann
Der Spielsound wird nicht leiser, wenn Discord oder eine andere Sprach-App das Mikrofon öffnet.

## Belege
Reine Geschmackssache, ohne Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
Gespräche gehen im lauten Spielsound leichter unter. Die Lautstärke regelst du selbst.

## Wann du es nicht nutzen solltest
Wenn Windows andere Töne bei Anrufen leiser machen soll.

## Quellen
1. https://learn.microsoft.com/en-us/windows/win32/coreaudio/stream-attenuation
