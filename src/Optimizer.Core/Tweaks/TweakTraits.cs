using System.Globalization;

namespace Optimizer.Core.Tweaks;

/// <summary>
/// What a user can notice after a change ("What is not working?"). Labels: "symptom.*". The docs lint ties every use to a
/// sentence of the tweak's page, so a new value needs its words in <see cref="Docs.DocLint"/> too.
/// </summary>
public enum Symptom
{
    /// <summary>Mouse, keyboard, pen or a keyboard shortcut.</summary>
    Input,
    Display,
    Sound,

    /// <summary>Internet, home network, Wi-Fi or VPN.</summary>
    Network,
    GameStart,

    /// <summary>Games or demanding programs run slower or stutter.</summary>
    Performance,

    /// <summary>More heat or fan noise.</summary>
    Heat,
    Notifications,
    Printing,

    /// <summary>Sleep, hibernation or waking up.</summary>
    Sleep,

    /// <summary>Camera, microphone or dictation.</summary>
    CameraMicrophone,

    /// <summary>Phone, Bluetooth or another PC.</summary>
    Devices,
    Search,

    /// <summary>Files, folders or cloud storage.</summary>
    Files,

    /// <summary>A website or a download.</summary>
    Websites,
    SignIn,
    Updates,

    /// <summary>A Windows or Office app, or a function of it.</summary>
    Apps,
}

/// <summary>Software and devices people want to know about before they apply anything. Labels: "touches.*".</summary>
public enum Touched { Capture, Audio, Usb, Overlay }

/// <summary>Why a tweak does not apply to this PC (<see cref="TweakEngine.WhyNotApplicable"/>). Labels: "notApplicable.*", but none for <see cref="Other"/>.</summary>
public enum NotApplicableReason
{
    /// <summary>Windows ignores the policy on this edition, Home as a rule.</summary>
    Edition,

    /// <summary>The User Choice Protection Driver runs and keeps every program from writing the value.</summary>
    ProtectionDriver,

    /// <summary>Another processor, graphics card, drive, amount of memory or form factor.</summary>
    Hardware,

    /// <summary>The program the setting belongs to is not installed.</summary>
    Program,

    /// <summary>Another version of Windows.</summary>
    WindowsVersion,

    /// <summary>Another power plan is active, and Windows has this setting only with Balanced.</summary>
    BalancedPlan,

    /// <summary>Anything else, also a fact that could not be read.</summary>
    Other,
}

/// <summary>What a PC would need another one of (<see cref="NotApplicableReason.Hardware"/>). Labels: "notApplicable.Hardware.*".</summary>
public enum HardwareInTheWay { Processor, GraphicsCard, Memory, Drives, Laptop, Desktop }

/// <summary>A Windows version down to the monthly update: build and update revision ("26300.9974").</summary>
public record WindowsRevision
{
    public required int Build { get; init; }
    public required int Revision { get; init; }

    /// <summary>Whether this PC (facts "os.build" and "os.revision") has this version or a later one; false when it is not known.</summary>
    public bool Reached(Facts facts) => facts.Get("os.build") is int build
        && (build > Build || build == Build && facts.Get("os.revision") is int revision && revision >= Revision);

    public sealed override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Build}.{Revision}");
}

/// <summary>Where and when a value was seen working.</summary>
public sealed record ProvenVersion : WindowsRevision
{
    public required DateOnly Date { get; init; }
}
