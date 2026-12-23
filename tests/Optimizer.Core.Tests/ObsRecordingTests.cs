using Optimizer.Core.Hardware.Probes;

namespace Optimizer.Core.Tests;

/// <summary>The recording folder from OBS Studio's own files, in the forms OBS has written them.</summary>
public sealed class ObsRecordingTests : IDisposable
{
    private readonly string _roaming = TestFolders.Create("obs");

    public void Dispose() => TestFolders.Delete(_roaming);

    private void Write(string file, string text)
    {
        var path = Path.Combine(_roaming, "obs-studio", file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
    }

    private void Profile(string name, string text) => Write($@"basic\profiles\{name}\basic.ini", text);

    private const string Simple = "[General]\nName=A\n\n[Output]\nMode=Simple\n\n[SimpleOutput]\nFilePath=C:\\\\Videos\\\\OBS\n\n[AdvOut]\nRecFilePath=C:\\\\Other\n";

    [Fact]
    public void TheFolderFollowsTheOutputMode()
    {
        Profile("A", Simple);
        Assert.Equal([@"C:\Videos\OBS"], ObsRecording.Folders(_roaming));
        Profile("A", Simple.Replace("Mode=Simple", "Mode=Advanced"));
        Assert.Equal([@"C:\Other"], ObsRecording.Folders(_roaming));
        Profile("A", "[Output]\r\nMode=Advanced\r\n[AdvOut]\r\nRecType=FFmpeg\r\nRecFilePath=C:/Other\r\nFFFilePath=C:/\r\n");
        Assert.Equal([@"C:\"], ObsRecording.Folders(_roaming));
    }

    [Fact]
    public void TheProfileInUseCounts()
    {
        Profile("A", Simple);
        Profile("B", Simple.Replace(@"C:\\Videos\\OBS", @"C:\\B"));
        Assert.Equal([@"C:\B", @"C:\Videos\OBS"], ObsRecording.Folders(_roaming)!.Order());
        Write("global.ini", "[Basic]\nProfileDir=A\n");
        Assert.Equal([@"C:\Videos\OBS"], ObsRecording.Folders(_roaming));
        // OBS 31 and later: user.ini, with the old file left behind.
        Write("user.ini", "[General]\nProfileDir=wrong section\n[Basic]\nProfile=B\nProfileDir=B\n");
        Assert.Equal([@"C:\B"], ObsRecording.Folders(_roaming));
    }

    /// <summary>What the files do not say is unknown, never "no recordings": OBS records to the Videos folder then.</summary>
    [Fact]
    public void AMissingFolderIsUnknown()
    {
        Assert.Null(ObsRecording.Folders(null));
        Assert.Empty(ObsRecording.Folders(_roaming)!); // no OBS
        Profile("A", "[Output]\nMode=Simple\n[SimpleOutput]\nRecQuality=Stream\n");
        Assert.Null(ObsRecording.Folders(_roaming));
        Profile("A", "\0\0 not an ini file");
        Assert.Null(ObsRecording.Folders(_roaming));
        Profile("A", "[Output]\nMode=Advanced\n[AdvOut]\nRecType=FFmpeg\nFFOutputToFile=false\nFFFilePath=C:\\\\Videos\n");
        Assert.Null(ObsRecording.Folders(_roaming));
        Profile("A", "[SimpleOutput]\nFilePath=relative\\\\folder\n");
        Assert.Null(ObsRecording.Folders(_roaming));
    }

    /// <summary>A network share is known, but no drive of this PC, and is never contacted.</summary>
    [Fact]
    public void ANetworkShareIsNoDriveOfThisPc()
    {
        Profile("A", "[SimpleOutput]\nFilePath=\\\\\\\\unreachable.invalid\\\\share\n");
        Assert.Empty(ObsRecording.Folders(_roaming)!);
    }
}
