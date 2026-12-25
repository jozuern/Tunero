# FPS-Limit unter der G-SYNC-Refresh-Rate

## Zusammenfassung
Setzt das globale NVIDIA-FPS-Limit 3 FPS unter die Refresh-Rate des G-SYNC-Monitors, damit Spiele, die schneller als der Monitor laufen, keine V-Sync-Verzögerung bekommen.

## So funktioniert es
NVIDIA speichert Treibereinstellungen in Profilen: einem globalen Profil und einem pro Spiel. Die App schreibt die dokumentierte Einstellung „Frame Rate Limiter“ (FRL_FPS) über NVIDIAs Schnittstelle für Treibereinstellungen in das globale Profil [1][2]. Spiele mit eigenem Wert in ihrem Profil behalten ihn. Rückgängig stellt den vorherigen Zustand wieder her: kein Limit oder das Limit, das du auf oder über der Refresh-Rate gesetzt hattest.

## Warum es helfen kann
Mit G-SYNC und erzwungenem V-Sync stößt ein Spiel, das schneller als die Refresh-Rate läuft, an die G-SYNC-Obergrenze, und V-Sync übernimmt. Blur Busters (eine unabhängige Testseite) hat mit einer Hochgeschwindigkeitskamera gemessen, dass doppelt gepuffertes V-Sync dann 2 bis 6 Bilder Verzögerung bringt [3]. Ein Limit 2 FPS unter der Refresh-Rate verhinderte das bei jeder getesteten Refresh-Rate. Blur Busters empfiehlt 3 FPS Abstand [4].

## Belege
Blur Busters hat 2017 mit einem Monitor mit G-SYNC-Modul unter Windows 10 gemessen. Das Prinzip (V-Sync-Pufferung an der Refresh-Obergrenze) gilt unverändert. Dass die NVIDIA App diese Einstellung als „Max. Bildfrequenz“ zeigt, ist auf einem echten PC noch nicht bestätigt, deshalb trägt der Fix das Abzeichen „Vorschau“.

## Nachteile & Risiken
Das Limit gilt für jedes Spiel ohne eigenen Wert. Die Framerate steigt nicht mehr darüber, ein FPS-Zähler kann also weniger anzeigen als vorher. Mit G-SYNC kostet das nichts Sichtbares, weil Bilder über der Refresh-Rate ohnehin nicht verzögerungsfrei angezeigt werden können. Ein Limiter im Spiel oder NVIDIA Reflex verzögert weniger. Nutze sie, wo ein Spiel sie bietet.

## Wann du es nicht nutzen solltest
Ohne G-SYNC, oder wenn du absichtlich ein anderes globales Limit nutzt.

## Quellen
1. https://archive.docs.nvidia.com/gameworks/content/gameworkslibrary/coresdk/nvapi/group__drsapi.html
2. https://github.com/NVIDIA/nvapi/blob/main/NvApiDriverSettings.h
3. https://blurbusters.com/gsync/gsync101-input-lag-tests-and-settings/4/
4. https://blurbusters.com/gsync/gsync101-input-lag-tests-and-settings/5/
