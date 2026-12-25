# Unusual autostart entries

## Summary
::: status Ok
No program starts from a place or with a value Windows does not use itself.
:::
::: status Unknown,Unsupported
Tunero could not read the places from which programs start.
:::
::: status Problem,Info
Something starts from a place that ordinary programs do not use. That can be fine. Look at each entry once and see if you know it.
:::

## Why it matters
Most programs start from the ordinary places Task Manager shows. Windows has many more: values at sign-in, programs that run in place of another one, files loaded into every program [1]. Few programs need them, and malware likes them because hardly anybody looks there. Security programs, tools for developers and leftovers of removed programs use them too, so an entry here is a question and not a verdict.

## How we detected it
We read the same places as the **Startup** page in Tunero and take the entries it marks as unusual: a changed value at sign-in, a program set to run in place of another, a command with every command prompt, a component replaced for this user only, a script tied to an event. Programs at sign-in are added when their signature is broken, which means that the file was changed after its maker signed it. A program without a signature alone is not on this list. A Microsoft program in place of another one, such as Process Explorer instead of Task Manager, is left out.

## How to fix
::: status Ok,Unknown,Unsupported
Nothing to do.
:::
::: status Problem,Info
1. Open the **Startup** page in Tunero and look for the entries from this result, also under the advanced places. Each shows its file and who signed it.
2. If you know the program and use it, keep the entry and choose **Ignore this result** in Tunero.
3. If you do not know it, check the file with VirusTotal on the Startup page in Tunero and search the web for its name.
4. If it belongs to a program you removed, or nobody knows it, turn it off or delete it there. Restart the PC and see if everything works.
5. If it comes back, run a full scan with Windows Security.
:::

## How to check the fix
Scan again. Entries you turned off or deleted should be gone from the list.

## Sources
1. https://learn.microsoft.com/en-us/sysinternals/downloads/autoruns
