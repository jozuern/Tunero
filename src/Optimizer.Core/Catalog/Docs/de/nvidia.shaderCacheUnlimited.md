# NVIDIA-Shader-Cache: unbegrenzt

## Zusammenfassung
Der NVIDIA-Shader-Cache darf auf dem Laufwerk ohne Größenlimit wachsen, damit kompilierte Shader nicht gelöscht und neu kompiliert werden müssen.

## So funktioniert es
Spiele kompilieren ihre Shader für deine Grafikkarte. Der Treiber speichert das Ergebnis auf dem Datenträger und nutzt es beim nächsten Mal wieder. „Shader-Cache-Größe“ in den NVIDIA-Treibereinstellungen legt fest, wie viel Speicherplatz der Treiber dafür höchstens belegen darf: deaktiviert, unbegrenzt oder eine Größe von 128 MB bis 100 GB [1]. Tunero schreibt den Höchstwert, den NVIDIAs Header-Datei für diese Einstellung vorsieht, ins globale Profil [3].

## Warum es helfen kann
Wer viele große Spiele spielt, hat irgendwann einen vollen Cache, und Shader müssen neu kompiliert werden. Das macht sich als Ruckeln in den ersten Minuten einer Sitzung bemerkbar.

## Belege
Der Standard des Treibers liegt bei 16 GB [2]. NVIDIA rät zu einem Limit, das für die Spiele reicht, die du am meisten spielst [1]. „Unbegrenzt“ bringt nur etwas, wenn deine Spiele mehr als den Standard brauchen.

## Nachteile & Risiken
Mit vielen Spielen kann der Cache viel Speicherplatz belegen. Ein neuer Treiber leert ihn, und die ersten Sitzungen danach können ruckeln, während die Shader neu kompiliert werden [1]. Du kannst ihn auch selbst in den NVIDIA-Cache-Ordnern löschen [2].

## Wann du es nicht nutzen solltest
Auf einem kleinen, fast vollen Systemlaufwerk.

## Quellen
1. https://www.nvidia.com/content/Control-Panel-Help/vLatest/en-us/mergedProjects/nv3d/Manage_3D_Settings_(reference).htm
2. https://nvidia.custhelp.com/app/answers/detail/a_id/5735/~/deleting-nvidia-shader-cache-files
3. https://github.com/NVIDIA/nvapi/blob/main/NvApiDriverSettings.h
