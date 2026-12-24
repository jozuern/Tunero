# Set the display to its highest refresh rate

## Summary
Sets the monitor to the highest refresh rate Windows offers at its current resolution, the same as choosing it in Settings > System > Display.

## How it works
The app changes the display mode with the Windows display API: same resolution, highest offered refresh rate [1]. The new mode takes effect right away and is saved in your user profile [1]. Undo sets the previous rate again.

## Why it can help
At 144 Hz instead of 60 Hz the screen shows a new image every 6.9 ms instead of every 16.7 ms: smoother motion and less delay.

## Evidence
The refresh rate directly limits how many frames you can see. The gain grows with the gap: large from 60 to 144 Hz (16.7 to 6.9 ms per image), small from 144 to 165 Hz (6.9 to 6.1 ms).

## Trade-offs & risks
If the screen stays black or flickers, the cable or a port cannot carry this rate. Windows does not ask for confirmation and does not switch back on its own after a change made by an app. Use Undo on the **Changes** page from another display, or set a lower rate in Settings > System > Display > Advanced display.

If it is your only display, try another cable or a TV first. If that does not help, start Windows with low-resolution video: it then uses a low refresh rate, and you can choose another one [2]. The way there without a picture: turn the PC on and hold the power button as soon as the logo appears until it turns off, twice in a row. At the third start, Windows opens the recovery options [3]; choose **Troubleshoot > Advanced options > Startup Settings > Restart** and then option **3** [2]. With an encrypted drive, Windows asks for the recovery key [2].

## When not to use it
Not needed if the display already runs at its maximum.

## Sources
1. https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-changedisplaysettingsexw
2. https://support.microsoft.com/en-us/windows/windows-startup-settings-1af6ec8c-4d4a-4b23-adb7-e76eef0b847f
3. https://support.microsoft.com/en-us/windows/windows-recovery-environment-0eb14733-6301-41cb-8d26-06a12b42770b
