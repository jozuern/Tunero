# NVIDIA settings for this game

## Summary
Sets V-Sync, the frame limit and, if you want, the power mode only for this game, in its NVIDIA driver profile. Other games keep their settings. Undo puts the profile back.

## How it works
NVIDIA stores driver settings in profiles: a global one and one per game. A value in the game's profile wins over the global one. The app writes only settings NVIDIA documents: "Vertical Sync", "Frame Rate Limiter", "Maximum pre-rendered frames" and the power management mode [1][2]. If the driver has no profile for the game, the app creates one named "Tunero: " plus the game's file name. Undo puts every value back or removes it if the profile had none.
**No tearing** forces V-Sync on for the game. On a monitor with G-SYNC it adds a limit 3 FPS below the refresh rate; a game with NVIDIA Reflex sets such a limit itself when G-SYNC and V-Sync are on, so it gets none [3].
**Lowest delay** turns V-Sync and the driver's limit off for the game, so frames appear as soon as they are done and the picture can tear. In games without Reflex it also lets the processor prepare only one frame ahead.

## Why it can help
The right choice depends on the game: a slow game looks best without torn images, in a fast shooter many players prefer the shorter delay. In the global settings one choice hits all games.

## Evidence
Blur Busters (a third-party test site) recommends G-SYNC, V-Sync in the driver and a limit at least 3 FPS below the refresh rate after its input lag tests [3]. NVIDIA writes that V-Sync removes tearing but can add input delay [4]. "Lowest delay" is a preference, not a measured gain on your PC: compare both with the benchmark. How the NVIDIA App shows the changed profile is not yet confirmed on a real PC, so the change carries the badge "Preview".

## Trade-offs & risks
With "No tearing" the frame rate no longer rises above the limit or the refresh rate, so an FPS counter can show less than before. Without G-SYNC, V-Sync also adds delay when the game runs faster than the monitor [4]. With "Lowest delay" the picture tears, and without a limit the graphics card works harder: more heat and noise. The settings apply the next time the game starts.

## When not to use it
If the game already runs the way you like it. A frame limiter in the game itself works with less delay than one outside it [5]: use that where there is one.

## Sources
1. https://archive.docs.nvidia.com/gameworks/content/gameworkslibrary/coresdk/nvapi/group__drsapi.html
2. https://github.com/NVIDIA/nvapi/blob/main/NvApiDriverSettings.h
3. https://blurbusters.com/gsync/gsync101-input-lag-tests-and-settings/14/
4. https://www.nvidia.com/en-us/geforce/news/what-is-fps-and-how-it-helps-you-win-games/
5. https://blurbusters.com/gsync/gsync101-input-lag-tests-and-settings/11/
