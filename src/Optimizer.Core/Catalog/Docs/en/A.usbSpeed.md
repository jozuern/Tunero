# USB 3 devices at USB 2 speed
::: status Ok,Unknown,Unsupported
# Speed of USB 3 devices
:::

## Summary
::: status Info
::: if one
{{names}} can do USB 3 but runs at USB 2 speed. Another port or another cable can make copying much faster.
:::
::: ifnot one
{{count}} devices can do USB 3 but run at USB 2 speed: {{names}}. Another port or another cable can make copying much faster.
:::
:::
::: status Ok
No USB 3 device is held back at USB 2 speed.
:::
::: status Unknown,Unsupported,Problem
We could not read at which speed the USB devices run.
:::

## Why it matters
USB 3 carries up to 5 Gbit/s, USB 2 up to 480 Mbit/s [1]. You notice it with an external drive, a card reader or a capture card. It makes no difference for a device that sends little data, and none for charging.

## How we detected it
We ask the USB hubs of this PC at which speed each connected device runs and whether it can do USB 3 [2]. Hubs themselves and devices built into the PC are left out.

## How to fix
::: status Info
1. If the device is slow enough to bother you, plug it into another port. USB 3 ports are often blue inside or marked with SS [1]. On a desktop PC, try the ports on the back.
2. Use another cable. A USB 2 cable fits as well and keeps the device at USB 2 speed, and a damaged USB 3 cable can do the same [1].
3. If a hub or dock is in between, connect the device directly to the PC: behind a USB 2 hub every device runs at USB 2 speed [1].
:::
::: status Ok,Unknown,Unsupported
Nothing to do.
:::

## How to check the fix
Run the scan again. The device should no longer be listed as running at USB 2 speed.

## Sources
1. https://learn.microsoft.com/en-us/windows-hardware/drivers/usbcon/usb-faq--introductory-level
2. https://learn.microsoft.com/en-us/windows-hardware/drivers/ddi/usbioctl/ns-usbioctl-_usb_node_connection_information_ex_v2_flags
