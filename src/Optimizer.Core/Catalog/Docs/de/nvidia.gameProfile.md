# NVIDIA-Einstellungen für dieses Spiel

## Zusammenfassung
Setzt V-Sync, FPS-Limit und auf Wunsch die Energieverwaltung nur für dieses Spiel, in seinem NVIDIA-Profil. Andere Spiele behalten ihre Einstellungen. Rückgängig machen stellt das Profil wieder her.

## So funktioniert es
NVIDIA speichert Treibereinstellungen in Profilen: einem globalen und einem pro Spiel. Ein Wert im Profil des Spiels geht vor. Tunero schreibt nur Einstellungen, die NVIDIA dokumentiert: „Vertical Sync“, „Frame Rate Limiter“, „Maximum pre-rendered frames“ und den Energieverwaltungsmodus [1][2]. Hat der Treiber kein Profil für das Spiel, legt Tunero eines an, mit dem Namen „Tunero: “ und dem Dateinamen des Spiels. Rückgängig machen stellt jeden Wert wieder her oder entfernt ihn, wenn das Profil keinen hatte.
**Kein Tearing** erzwingt V-Sync für das Spiel. An einem Monitor mit G-SYNC kommt ein Limit 3 FPS unter der Refresh-Rate dazu. Ein Spiel mit NVIDIA Reflex setzt so ein Limit selbst, wenn G-SYNC und V-Sync an sind, und bekommt deshalb keines [3].
**Geringste Verzögerung** schaltet V-Sync und das Treiberlimit für das Spiel aus. Bilder erscheinen dann, sobald sie fertig sind, und können zerreißen. In Spielen ohne Reflex bereitet der Prozessor außerdem nur noch ein Bild im Voraus vor.

## Warum es helfen kann
Was passt, hängt vom Spiel ab: Ein ruhiges Spiel sieht ohne zerrissene Bilder am besten aus, in einem schnellen Shooter ist vielen die kürzere Verzögerung wichtiger. In den globalen Einstellungen trifft eine Wahl alle Spiele.

## Belege
Blur Busters (eine unabhängige Testseite) empfiehlt nach eigenen Latenztests G-SYNC, V-Sync im Treiber und ein Limit mindestens 3 FPS unter der Refresh-Rate [3]. Laut NVIDIA verhindert V-Sync Tearing, kann aber die Eingabe verzögern [4]. „Geringste Verzögerung“ ist eine Vorliebe und kein gemessener Gewinn auf deinem PC. Vergleiche beides mit dem Benchmark. Wie die NVIDIA App das geänderte Profil zeigt, ist auf einem echten PC noch nicht bestätigt. Deshalb trägt die Änderung das Abzeichen „Vorschau“.

## Nachteile & Risiken
Bei „Kein Tearing“ steigt die Framerate nicht mehr über das Limit oder die Refresh-Rate, ein FPS-Zähler kann also weniger anzeigen als vorher. Ohne G-SYNC verzögert V-Sync außerdem die Eingabe, wenn das Spiel schneller läuft als der Monitor [4]. Bei „Geringste Verzögerung“ zerreißt das Bild, und ohne Limit arbeitet die Grafikkarte mehr und wird wärmer und lauter. Die Einstellungen gelten ab dem nächsten Start des Spiels.

## Wann du es nicht nutzen solltest
Wenn das Spiel schon so läuft, wie es dir gefällt. Ein FPS-Limiter im Spiel selbst verzögert weniger als einer außerhalb [5]. Nutze ihn, wo es einen gibt.

## Quellen
1. https://archive.docs.nvidia.com/gameworks/content/gameworkslibrary/coresdk/nvapi/group__drsapi.html
2. https://github.com/NVIDIA/nvapi/blob/main/NvApiDriverSettings.h
3. https://blurbusters.com/gsync/gsync101-input-lag-tests-and-settings/14/
4. https://www.nvidia.com/en-us/geforce/news/what-is-fps-and-how-it-helps-you-win-games/
5. https://blurbusters.com/gsync/gsync101-input-lag-tests-and-settings/11/
