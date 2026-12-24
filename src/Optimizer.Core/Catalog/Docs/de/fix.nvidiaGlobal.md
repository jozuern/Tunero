# Bremsende globale NVIDIA-Einstellungen zurücksetzen

## Zusammenfassung
Setzt globale NVIDIA-Einstellungen, die Spiele begrenzen (FPS-Limit, Energieverwaltungsmodus), auf den Treiberstandard zurück. Ist G-SYNC an, kommt das Limit stattdessen knapp unter die Refresh-Rate.

## So funktioniert es
NVIDIA speichert Treibereinstellungen in Profilen: einem globalen und einem pro Spiel. Die App entfernt die genannten Einstellungen über NVIDIAs Schnittstelle für Treibereinstellungen aus dem globalen Profil [1]. Spielprofile bleiben, wie sie sind. Rückgängig schreibt die vorherigen Werte zurück.

Ist G-SYNC an, entfernt die App ein niedriges FPS-Limit nicht, sondern setzt es 3 FPS unter die Refresh-Rate. Ohne Limit verließe ein Spiel, das schneller als der Monitor läuft, den G-SYNC-Bereich: mit zerrissenen Bildern oder V-Sync-Verzögerung. Blur Busters (eine unabhängige Testseite) hat 3 FPS unter der Refresh-Rate als sichersten Abstand ermittelt [4].

## Warum es helfen kann
Ein globales FPS-Limit weit unter der Refresh-Rate oder ein auf Minimum gestellter Energieverwaltungsmodus bremst jedes Spiel. Ohne beides läuft jedes Spiel so, wie der Treiber es vorsieht.

## Belege
Ein FPS-Limit begrenzt die Framerate absichtlich, und der minimale Energieverwaltungsmodus hält die Grafikkarte auf niedrigeren Takten. Entfernst du beides, gilt wieder das normale Verhalten. In der NVIDIA-Systemsteuerung ist das FPS-Limit standardmäßig aus [2], und die Header-Datei der Treibereinstellungen legt als Standard für den Energieverwaltungsmodus „Optimale Leistung“ fest [3].

## Nachteile & Risiken
Hast du das Limit bewusst gesetzt, etwa gegen Hitze oder Lärm, verlierst du es. Setze es dann pro Spiel.

## Wann du es nicht nutzen solltest
Wenn du bewusst ein globales FPS-Limit nutzt.

## Quellen
1. https://archive.docs.nvidia.com/gameworks/content/gameworkslibrary/coresdk/nvapi/group__drsapi.html
2. https://www.nvidia.com/content/Control-Panel-Help/vLatest/en-us/mergedProjects/nv3d/Manage_3D_Settings_(reference).htm
3. https://github.com/NVIDIA/nvapi/blob/main/NvApiDriverSettings.h
4. https://blurbusters.com/gsync/gsync101-input-lag-tests-and-settings/5/
