# Turn a Windows feature on or off

## Summary
Turns this optional Windows feature on or off with DISM, like "Turn Windows features on or off" in Control Panel. Usually needs a restart.

## How it works
The app runs DISM to enable or disable the feature [1]. Turning a feature off keeps its files, so turning it on again works offline in most cases. Turning on DirectPlay also turns on the feature above it, `LegacyComponents`. Undo restores the previous state of every feature that was changed. If a version before 2.0 turned DirectPlay on, Undo turns off only DirectPlay: that version did not record that `LegacyComponents` came with it.

## Why it can help
Features you do not use (for example SMB 1.0) are one less thing that can be attacked. Turning off hypervisor features (Hyper-V, Virtual Machine Platform, Sandbox) stops the hypervisor from starting, unless memory integrity or another feature still needs it.

## Evidence
Most features have no effect on games. Whether the hypervisor alone costs frame rate is disputed: ComputerBase measured no difference [3], Tom's Hardware 4 to 5 % on average [4]. Memory integrity, which needs the hypervisor, costs more on older processors [2].

## Trade-offs & risks
Programs that need the feature stop working (for example WSL, virtual machines, old games without DirectPlay).

## When not to use it
If a program you use needs the feature.

## Sources
1. https://learn.microsoft.com/en-us/windows-hardware/manufacture/desktop/enable-or-disable-windows-features-using-dism
2. https://learn.microsoft.com/en-us/windows/security/hardware-security/enable-virtualization-based-protection-of-code-integrity
3. https://www.computerbase.de/artikel/betriebssysteme/windows-11-ul-benchmarks-weist-auf-leistungsverlust-durch-vbs-hin.78126/
4. https://www.tomshardware.com/news/windows-11-gaming-benchmarks-performance-vbs-hvci-security
