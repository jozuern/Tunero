# Set boot options of other tools back to the Windows default

## Summary
Expert, boot configuration: removes boot options another tool or a guide set, and puts memory protection (DEP) back to its default. Needs a restart.

## How it works
Boot options live in the boot configuration, which Windows reads before it starts. Removing an option makes Windows use its default again [1]. Only memory protection is written instead of removed: the option `nx` goes back to OptIn, which protects Windows' own parts and the programs that ask for it. The app exports the whole boot configuration before it changes anything.

## Why it can help
Without the timer options Windows picks its timer itself. Without the test mode it again refuses drivers that carry only a test signature, and with DEP harmful code cannot run in protected memory [1].

## Evidence
Microsoft documents every one of these options, and says of the timer options that they should only be used for debugging [1]. We know of no measurement that shows a gain in games from setting or removing them.

## Trade-offs & risks
A boot configuration change. If BitLocker is on, have your recovery key ready: Microsoft notes that BitLocker may need to be suspended before boot options change [1]. A driver that has only a test signature no longer loads after the test mode is off, and the device or program it belongs to stops working. If the PC does not start correctly, System Restore does not help, because it does not restore the boot configuration. Open the recovery environment (switch the PC off twice in a row while Windows starts and the next start opens it [3]; then Troubleshoot > Advanced options > Command Prompt) and run `bcdedit /set {default}` with the option and its old value. The app keeps the exported boot configuration in its data folder; `bcdedit /import <file>` restores it from there [2].

## When not to use it
If you develop drivers, or need a program that brings a test-signed driver. Only change boot settings with physical access to the PC.

## Sources
1. https://learn.microsoft.com/en-us/windows-hardware/drivers/devtest/bcdedit--set
2. https://learn.microsoft.com/en-us/windows-hardware/manufacture/desktop/bcdedit-command-line-options
3. https://learn.microsoft.com/en-us/windows-hardware/manufacture/desktop/windows-recovery-environment--windows-re--technical-reference
