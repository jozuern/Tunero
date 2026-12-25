# Remote control

## Summary
::: status Ok
None of the well-known programs for controlling this PC from elsewhere was found.
:::
::: status Unknown,Unsupported
Tunero could not look for programs that control this PC from elsewhere.
:::
::: status Problem,Info
Someone can see and control this PC with this program. That is fine if you set it up yourself or know who did and why.
:::

## Why it matters
Programs like this one are useful: family members help each other with them, IT support works with them, and some people use them to reach their own PC. None of them is malware.

Callers who claim to be from Microsoft use the same programs. They talk people into installing one and then have the PC in their hands. Microsoft does not make unsolicited calls to offer technical support or to ask for personal or financial information [1].

## How we detected it
We compare the services, the programs at sign-in, the running programs and the list of installed programs with a list of well-known remote control programs, and check who signed the file. The list is not complete, and Quick Assist, which is part of Windows, is not on it: it needs a new code for every session.
::: if unconfirmed
Only the file name fits here. The signature of the maker is missing, so this can also be another program with the same name or a changed copy.
:::

## How to fix
::: status Ok,Unknown,Unsupported
Nothing to do.
:::
::: status Problem,Info
**You know the program:** keep it and choose **Ignore this result** in Tunero. Check that it has a strong password of its own, or that it only runs when you need it.

**You do not know where it comes from:** ask the people who use or look after this PC first.

**A caller talked you into it:**
1. Disconnect the PC from the internet.
2. Remove the program: **Remove apps** page, "Installed programs". A program that was only downloaded is not in that list: end it and delete the file.
3. Run a full scan with Windows Security [1].
4. Change the passwords you typed or had open during the call [1]. Do it on another device, and start with your email and your bank.
5. Call your bank if you paid something or it was open on the screen.
6. Consider resetting the PC: Microsoft advises it when a scammer had access [1].
:::

## How to check the fix
Restart the PC and scan again. The program should no longer be listed.

## Sources
1. https://support.microsoft.com/en-us/windows/protect-yourself-from-tech-support-scams-2ebf91bd-f94c-2a8a-e541-f5c800d18435
