# G-SYNC setup: V-Sync on and a frame limit

## Summary
Turns V-Sync on in the NVIDIA driver and limits the frame rate to 3 FPS below the refresh rate of the G-SYNC monitor, so games stay in the G-SYNC range. Undo takes back both.

## How it works
NVIDIA stores driver settings in profiles: a global profile and one per game. The app writes two documented settings into the global profile through NVIDIA's driver settings API [1][2]: "Vertical Sync" to on and "Frame Rate Limiter" to 3 FPS below the refresh rate. Games with their own value in their profile keep it. Undo puts back what was there before, both together.

## Why it can help
G-SYNC follows a game only up to the refresh rate of the monitor. A faster game leaves that range: without V-Sync the picture tears, with V-Sync alone delay is added. With the limit the game never gets there, and V-Sync in the driver keeps the picture whole when single frames are late. That is the setup Blur Busters (a third-party test site) recommends after its input lag tests [3]. Turn V-Sync off inside your games then; the driver does it [3].

## Evidence
Blur Busters measured with a high-speed camera in 2017, on a monitor with a G-SYNC module: V-Sync at the refresh rate added 2 to 6 frames of delay, and a limit 2 FPS below it avoided that at every refresh rate they tested [4][5]. That the NVIDIA App shows the two settings as "Vertical sync" and "Max Frame Rate" is not yet confirmed after this change on a real PC, so it carries the badge "Preview".

## Trade-offs & risks
Both settings apply to every game without its own value, also on a monitor without G-SYNC on the same card. The frame rate no longer rises above the limit, so an FPS counter can show less than before. The driver's limit has a little more delay than a game's own limiter or NVIDIA Reflex; use those where a game has them. In single games the driver's limit can feel less smooth than another limiter [3].

## When not to use it
If you want the lowest delay and do not mind torn images, or when you use another global limit on purpose. Games with NVIDIA Reflex set their own limit when G-SYNC and V-Sync are on [3].

## Sources
1. https://archive.docs.nvidia.com/gameworks/content/gameworkslibrary/coresdk/nvapi/group__drsapi.html
2. https://github.com/NVIDIA/nvapi/blob/main/NvApiDriverSettings.h
3. https://blurbusters.com/gsync/gsync101-input-lag-tests-and-settings/14/
4. https://blurbusters.com/gsync/gsync101-input-lag-tests-and-settings/4/
5. https://blurbusters.com/gsync/gsync101-input-lag-tests-and-settings/5/
