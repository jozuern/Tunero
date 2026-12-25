# Windows Photo Viewer for pictures

## Summary
Lets you choose the old Windows Photo Viewer for JPG, PNG and BMP pictures. You still pick it as the default app yourself.

## How it works
Windows 11 still contains the Photo Viewer of Windows 7, but hides it by default [1]. The app adds .jpg, .jpeg, .png and .bmp to the file types the Photo Viewer lists as its own [1]. Then right-click a picture, choose Open with > Choose another app and pick Windows Photo Viewer, or set it under Settings > Apps > Default apps [2]. Microsoft does not document these values.

## Why it can help
The Photo Viewer opens a picture in a small, plain window without editing or cloud functions.

## Evidence
One guide, written for Windows 10 and also covering Windows 11, describes these values [1], a second one uses other values under the same key [2]. In our test on Windows 11 26H2 a JPG, JPEG, PNG and BMP picture opened in the Photo Viewer; before, it was not in the list under Open with. No effect on games.

## Trade-offs & risks
The app does not add newer formats such as HEIC or WebP, and Microsoft has not developed it further for years. After undo, pictures you gave to the Photo Viewer need another default app.

## When not to use it
If the Photos app does what you need.

## Sources
1. https://www.ninjaone.com/blog/how-to-restore-windows-photo-viewer/
2. https://winaero.com/how-to-enable-windows-photo-viewer-in-windows-11
