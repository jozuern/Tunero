# G-SYNC-Einrichtung: V-Sync an und ein FPS-Limit

## Zusammenfassung
Schaltet V-Sync im NVIDIA-Treiber ein und begrenzt die Framerate auf 3 FPS unter der Refresh-Rate des G-SYNC-Monitors. So bleiben Spiele im G-SYNC-Bereich. Rückgängig machen nimmt beides zurück.

## So funktioniert es
NVIDIA speichert Treibereinstellungen in Profilen: einem globalen und einem pro Spiel. Tunero schreibt zwei dokumentierte Einstellungen über NVIDIAs Schnittstelle für Treibereinstellungen in das globale Profil [1][2]: „Vertical Sync“ auf an und „Frame Rate Limiter“ auf 3 FPS unter der Refresh-Rate. Spiele mit eigenem Wert in ihrem Profil behalten ihn. Rückgängig machen stellt den vorherigen Zustand wieder her, beides zusammen.

## Warum es helfen kann
G-SYNC folgt einem Spiel nur bis zur Refresh-Rate des Monitors. Ein schnelleres Spiel verlässt diesen Bereich: Ohne V-Sync reißt das Bild, mit V-Sync allein kommt Verzögerung dazu. Mit dem Limit kommt das Spiel gar nicht erst dorthin, und V-Sync im Treiber hält das Bild zusammen, wenn einzelne Bilder zu spät kommen. Genau das empfiehlt Blur Busters (eine unabhängige Testseite) nach eigenen Latenztests [3]. Schalte V-Sync dann in deinen Spielen aus, das übernimmt der Treiber [3].

## Belege
Blur Busters hat 2017 mit einer Hochgeschwindigkeitskamera an einem Monitor mit G-SYNC-Modul gemessen: V-Sync an der Refresh-Rate brachte 2 bis 6 Bilder Verzögerung, und ein Limit 2 FPS darunter verhinderte das bei jeder getesteten Refresh-Rate [4][5]. Dass die NVIDIA App die beiden Einstellungen nach dieser Änderung als „Vertikale Synchronisierung“ und „Max. Bildfrequenz“ zeigt, ist auf einem echten PC noch nicht bestätigt. Deshalb trägt sie das Abzeichen „Vorschau“.

## Nachteile & Risiken
Beide Einstellungen gelten für jedes Spiel ohne eigenen Wert, auch auf einem Monitor ohne G-SYNC an derselben Karte. Die Framerate steigt nicht mehr über das Limit, ein FPS-Zähler kann also weniger anzeigen als vorher. Das Treiberlimit verzögert etwas mehr als ein Limiter im Spiel oder NVIDIA Reflex. Nutze die, wo ein Spiel sie hat. In einzelnen Spielen kann sich das Treiberlimit weniger flüssig anfühlen als ein anderer Limiter [3].

## Wann du es nicht nutzen solltest
Wenn du die kleinste Verzögerung willst und dich zerrissene Bilder nicht stören, oder wenn du bewusst ein anderes globales Limit nutzt. Spiele mit NVIDIA Reflex setzen ihr Limit selbst, wenn G-SYNC und V-Sync an sind [3].

## Quellen
1. https://archive.docs.nvidia.com/gameworks/content/gameworkslibrary/coresdk/nvapi/group__drsapi.html
2. https://github.com/NVIDIA/nvapi/blob/main/NvApiDriverSettings.h
3. https://blurbusters.com/gsync/gsync101-input-lag-tests-and-settings/14/
4. https://blurbusters.com/gsync/gsync101-input-lag-tests-and-settings/4/
5. https://blurbusters.com/gsync/gsync101-input-lag-tests-and-settings/5/
