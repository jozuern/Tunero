# Tunero brand

## App icon

A blue chip square (gradient from #2B8EE0 at the top left to #0068C2 at the bottom right, pins #0058A6) holding a white tuning knob. The knob's blue pointer (#0078D4) sits at 45 degrees and points at a white index dot on the chip. Transparent background, no outline.

| File | Use |
|---|---|
| `tunero-icon.svg` | Master drawing (48 unit grid) |
| `tunero-icon-mono.svg` | Single color (`currentColor`); the knob's rim, pointer and index dot are knockouts |
| `hinted/tunero-icon-{16,20,24,32}.svg`, `hinted/tunero-icon-mono-{16,20,24,32}.svg` | Pixel-grid redraws for small sizes; the 16 px version drops the index dot |
| `tunero-icon-1024.png`, `tunero-icon-256.png` | Raster exports (the 256 px one is the README's icon and the Chocolatey package icon) |
| `logo-light.svg`, `logo-dark.svg` | Icon with the "Tunero" wordmark, in #1B1B1B (light) or white (dark) |

The app's own icon files are in `src/Optimizer.App/Assets` (`app.ico` and 16, 24 and 32 px PNGs).

Rules: at 32 px and below, use the hinted files, not a scaled master. Recolor only the mono version.

## Type

The wordmark uses Segoe UI Variable Display Semibold, a Windows system font that is not shipped. The SVG wordmarks use live text with a Segoe UI to system-ui fallback; convert the text to outlines before using them outside Windows. The app itself uses the Windows accent color and the WPF-UI theme brushes.
