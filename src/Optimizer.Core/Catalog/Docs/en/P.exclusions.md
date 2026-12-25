# Exclusions of Microsoft Defender

## Summary
::: status Ok
None of the riskiest exclusions Microsoft names is set in Microsoft Defender.
:::
::: status Unknown,Unsupported,Info
::: if notElevated
Windows shows the exclusions of Microsoft Defender only to administrators. Start Tunero as administrator and scan again.
:::
::: ifnot notElevated
Tunero could not read the exclusions of Microsoft Defender. Windows Security lists them under Virus & threat protection > Manage settings.
:::
:::
::: status Problem
Microsoft Defender was told to skip places or file types that malware likes to use. Microsoft advises against these exclusions.
:::

## Why it matters
An exclusion is a blind spot: Defender does not look at what is in it, and Windows Security still reports that the PC is protected. Guides for games, mods and cracks tell people to add one, and malware adds them for itself. Microsoft lists the ones nobody should set, "even if you trust that the items aren't malicious", among them the whole drive C:, the temporary folders, programs (.exe) and PowerShell [1].

An entry on this list is no proof of malware. It means that Defender would not find any there.

## How we detected it
We read the exclusions from Microsoft Defender's own settings [2] and compare them with the Windows part of Microsoft's list. A folder that contains one of the listed folders counts too, and so does a whole drive. The folder of a single game or program is only counted under "Other exclusions": Microsoft advises against those too [1], but we do not count them as a problem, because many games ask for one. Windows shows the exclusions only to administrators. While another antivirus program protects the PC there is no result, because Defender's exclusions do nothing then.

## How to fix
::: status Ok,Unknown,Unsupported,Info
Nothing to do.
:::
::: status Problem
1. Open Windows Security > Virus & threat protection > Manage settings, scroll down to **Exclusions** and select **Add or remove exclusions**.
2. Remove the entries Tunero lists. If a game or program needs one, exclude only the single file, with its full path. Microsoft advises against whole program folders too [1].
3. Go back and run a full scan: Defender has not looked at the excluded places since the exclusion was added.

If an entry comes back by itself, or the page says that your administrator manages it on your own PC, a program is setting it. Then run a scan with Microsoft Defender Offline from the scan options.
:::

## How to check the fix
Scan again. The entries should be gone.

## Sources
1. https://learn.microsoft.com/en-us/defender-endpoint/defender-endpoint-exclusions-common-mistakes
2. https://learn.microsoft.com/en-us/previous-versions/windows/desktop/defender/msft-mppreference
