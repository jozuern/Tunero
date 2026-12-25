# Devices without a working driver
::: status Ok,Unknown,Unsupported
# Drivers of the devices
:::

## Summary
::: variant noDriver
::: status Problem,Info
::: if one
A device has no working driver: {{names}}. Until it gets one, it does not work, or only in part.
:::
::: ifnot one
{{count}} devices have no working driver: {{names}}. Until then they do not work, or only in part.
:::
:::
:::
::: variant failed
::: status Problem,Info
::: if one
Windows reports a problem with a device: {{names}}. It does not work, or only in part.
:::
::: ifnot one
Windows reports a problem with {{count}} devices: {{names}}. They do not work, or only in part.
:::
:::
:::
::: variant default
::: status Ok
Every connected device has a working driver.
:::
::: status Unknown,Info,Unsupported,Problem
We could not read the device list, so we do not know whether every device works. Scan again.
:::
:::

## Why it matters
Without a driver Windows does not know how to use a device. After a new installation this often affects the network, Bluetooth, sound or parts of the mainboard, and Device Manager marks it with a yellow sign.
::: if virtual
One of the devices was made by a program and is no hardware. Such leftovers usually harm nothing.
:::

## How we detected it
We ask Device Manager's own interface for the state of every connected device and show its error code [1]. Devices you turned off, that are not connected or that wait for a restart are left out. Graphics, network, Bluetooth, sound and storage count as a problem, everything else as a note.

## How to fix
::: variant noDriver,failed
1. Open Settings > Windows Update, install everything, then look under **Advanced options** > **Optional updates** for drivers.
::: if supportUrl
1. Install the chipset, network and sound drivers for your model from the maker's page: {{supportUrl}}
:::
::: ifnot supportUrl
1. Install the chipset, network and sound drivers for your model from the page of the mainboard's or PC's maker.
:::
1. Open Device Manager (right-click Start), right-click the device marked with a yellow sign and choose **Update driver** [1]. If it has no name, search the web for the ids Tunero shows for it.
::: if stopped
1. For code 43, unplug the device or turn the PC off completely, then try again. If the code stays, the device can be defective: Windows stopped it because it reported a problem [1].
:::
::: if blocked
1. For code 48 or 52, only a newer driver from the maker helps: Windows does not load the old one [1].
:::
1. If you do not need the device, turn it off there: right-click > **Disable device**. Then it is no longer listed here.
:::
::: variant default
Nothing to do.
:::

## How to check the fix
Run the scan again. The device must no longer be listed.

## Sources
1. https://support.microsoft.com/en-us/topic/error-codes-in-device-manager-in-windows-524e9e89-4dee-8883-0afa-6bca0456324e
