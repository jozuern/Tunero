# Windows updates

## Summary
::: status Ok
Windows installed an update within the last weeks, and updates are not paused.
:::
::: status Unknown,Unsupported
Tunero could not read when Windows was last updated. Look in Settings > Windows Update.
:::
::: status Problem,Info
::: variant pausedLong
Updates are paused until {{until}}. Windows itself allows 35 days at most, so a tool or script set this.
:::
::: variant paused
Updates are paused until {{until}}. After that date Windows installs them by itself.
:::
::: variant old
Windows has not installed an update for {{days}} days. Microsoft releases one every month.
:::
::: variant default
Windows has not installed an update for a while.
:::
:::

## Why it matters
On the second Tuesday of every month Microsoft releases an update that closes security holes. Each one contains all earlier ones [1], so a PC that skips a month catches up with the next. Without them, holes stay open that everybody can read about.
::: status Problem,Info
::: variant old
After 45 days one of these updates is missing, after 90 days two or more. The usual reasons are an update that fails every time, too little free space, a setting another tool left behind, or a PC that was switched off for long.
:::
::: variant paused
A pause is a setting of Windows and nothing is wrong with it for a few weeks.
:::
::: variant pausedLong
Windows offers a pause of 35 days at most [2]. A date further away keeps security updates away for as long.
:::
:::

## How we detected it
We read when Windows installed its newest cumulative update, from the list of installed update packages, and until when updates are paused. A Windows installed after that date counts from its installation. Windows' own "last installed" date is not used, because the daily definitions of Microsoft Defender count there as well. Nothing is searched or downloaded.
::: if managed
This PC is managed by an organization, which can decide itself when updates come. That is why this is a note and not a problem.
:::

## How to fix
::: status Ok,Unknown,Unsupported
Nothing to do.
:::
::: status Problem,Info
::: variant paused,pausedLong
1. Open Settings > Windows Update and resume the updates.
2. Let Windows install what it finds and restart the PC.
:::
::: variant old,default
::: if until
Updates are also paused until {{until}}. Resume them in Settings > Windows Update first, or nothing is installed before that date.
:::
1. Open Settings > Windows Update and select **Check for updates**. If the PC was off for long, this is all it needs.
2. If the page says that your organization manages the updates and this is your own PC, look for a result about what other tools left behind in this scan. It names the setting and can set it back.
3. If an update fails every time, make room on the Windows drive and use **Windows Update repair** on the **Fix a problem** page in Tunero.
4. If it still fails, Settings > System > Recovery > "Fix problems using Windows Update" installs Windows again and keeps your files, apps and settings [3]. This option is missing while a policy delays updates, also one set by Tunero [3].
:::
:::

## How to check the fix
Restart the PC and scan again. "Last Windows update" should show today's date.

## Sources
1. https://learn.microsoft.com/en-us/windows/deployment/update/release-cycle
2. https://support.microsoft.com/windows/manage-updates-in-windows-643e9ea7-3cf6-7da6-a25c-95d4f7f099fe
3. https://support.microsoft.com/en-us/Windows/Deployment/Install-Upgrade/fix-issues-by-reinstalling-the-current-version-of-windows
