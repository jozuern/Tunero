# DLSS model K instead of the 4.5 model

## Summary
Sets DLSS model K wherever the NVIDIA driver forces a newer one. On GeForce RTX 20 and 30 cards that brings back frame rate; the picture of the newer model is often better.

## How it works
The NVIDIA App stores the DLSS model it forces in the driver's profiles, one for all games and one per game. The app writes preset K into the profiles that name preset L, M or the latest now, through NVIDIA's driver settings API [3]. Other profiles and the games' files stay as they are. Undo writes back the preset that was there.

## Why it can help
The models of DLSS 4.5 use a number format (FP8) that these cards cannot calculate natively, so NVIDIA says they carry a heavier performance impact there and that owners may prefer model K [1].

## Evidence
TechSpot measured model M against model K in three games on a GeForce RTX 3090: 10 to 26 % fewer frames at 4K and 6 to 17 % fewer at 1440p, and recommends K for these cards [2]. Whether the NVIDIA App shows the changed value right away is not yet confirmed on such a card, so the fix carries the badge "Preview".

## Trade-offs & risks
Model K shows more ghosting and shimmering in some scenes than the newer models [2]. A game that is running keeps its model until it starts again.

## When not to use it
If you like the picture of the newer model and the frame rate is high enough, or on RTX 40 and newer cards, where the loss is small [2].

## Sources
1. https://www.nvidia.com/en-us/geforce/news/dlss-4-5-super-resolution-available-now/
2. https://www.techspot.com/article/3080-nvidia-dlss-45-vs-dlss-4/
3. https://github.com/NVIDIA/nvapi/blob/main/NvApiDriverSettings.h
