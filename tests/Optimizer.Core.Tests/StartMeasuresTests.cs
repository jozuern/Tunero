using System.Text;
using Optimizer.Core.Startup;

namespace Optimizer.Core.Tests;

/// <summary>Windows' own measurement of what starts at sign-in, from files in a temp folder: which one counts, what it says about an entry, and nothing where it says nothing.</summary>
public sealed class StartMeasuresTests : IDisposable
{
    private const string Sid = "S-1-5-21-1-2-3-1001";
    private readonly string _folder = Directory.CreateTempSubdirectory("tunero-start").FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    private static string Process(string name, long cpu, long disk, string? command = null) => $"""
        <Process Name="{name}" PID="6208" StartedInTraceSec="48.500"><StartTime>2020/09/11:18:12:48.6685573</StartTime>
        <CommandLine><![CDATA["{name}" {command}]]></CommandLine><DiskUsage Units="bytes">{disk}</DiskUsage><CpuUsage Units="us">{cpu}</CpuUsage>
        <ParentPID>6016</ParentPID><ParentName>explorer.exe</ParentName></Process>
        """;

    private void Write(int number, DateTime written, params string[] processes)
    {
        var file = Path.Combine(_folder, $"{Sid}_StartupInfo{number}.xml");
        File.WriteAllText(file, $"""<?xml version="1.0" encoding="UTF-16"?><StartupData IntervalStartMs="0" IntervalEndMs="90000">{string.Concat(processes)}</StartupData>""", Encoding.Unicode);
        File.SetLastWriteTimeUtc(file, written);
    }

    [Theory]
    [InlineData(1_000_001, 0, StartImpact.Large)]
    [InlineData(0, 3 * 1024 * 1024 + 1, StartImpact.Large)]
    [InlineData(1_000_000, 0, StartImpact.Noticeable)]
    [InlineData(0, 300 * 1024, StartImpact.Noticeable)]
    [InlineData(299_999, 300 * 1024 - 1, StartImpact.Small)]
    public void TheStepsAreMicrosofts(long cpu, long disk, StartImpact expected) => Assert.Equal(expected, StartMeasures.Of(cpu, disk));

    [Fact]
    public void TheNewestFileOfTheAccountCounts()
    {
        Write(1, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), Process(@"C:\App\app.exe", 5_000_000, 0));
        Write(2, new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc), Process(@"C:\App\app.exe", 20_000, 325120));
        File.WriteAllText(Path.Combine(_folder, "S-1-5-21-9_StartupInfo9.xml"), "<StartupData>" + Process(@"C:\App\app.exe", 5_000_000, 0) + "</StartupData>");
        var read = StartMeasures.Read(Sid, _folder);
        Assert.True(read.HasAny);
        Assert.Equal(StartImpact.Noticeable, read.Of(@"c:\app\APP.exe", null, shared: false));
        Assert.Null(read.Of(@"C:\App\other.exe", null, shared: false));
        Assert.Null(read.Of(null, null, shared: false));
    }

    [Fact]
    public void AProgramWithSeveralProcessesCountsAsAWhole()
    {
        Write(1, DateTime.UtcNow, Process(@"C:\App\app.exe", 600_000, 0), Process(@"C:\App\app.exe", 600_000, 0, "--type=renderer"));
        Assert.Equal(StartImpact.Large, StartMeasures.Read(Sid, _folder).Of(@"C:\App\app.exe", @"""C:\App\app.exe""", shared: false));
    }

    /// <summary>One updater that starts two apps: each entry has the process with its own arguments, and one without such a process has no impact.</summary>
    [Fact]
    public void ASharedFileIsToldApartByItsArguments()
    {
        const string updater = @"C:\Apps\Update.exe";
        Write(1, DateTime.UtcNow, Process(updater, 2_000_000, 0, "--processStart  One.exe"), Process(updater, 10, 0, "--processStart Two.exe"));
        var read = StartMeasures.Read(Sid, _folder);
        Assert.Equal(StartImpact.Large, read.Of(updater, @"%Apps%\Update.exe --processStart One.exe", shared: true));
        Assert.Equal(StartImpact.Small, read.Of(updater, $"\"{updater}\" --processStart Two.exe", shared: true));
        Assert.Null(read.Of(updater, $"\"{updater}\" --processStart Three.exe", shared: true));
    }

    [Fact]
    public void WhatCannotBeReadSaysNothing()
    {
        Assert.False(StartMeasures.Read(null, _folder).HasAny);
        Assert.False(StartMeasures.Read(Sid, _folder).HasAny);
        Assert.False(StartMeasures.Read(Sid, Path.Combine(_folder, "missing")).HasAny);
        File.WriteAllText(Path.Combine(_folder, $"{Sid}_StartupInfo1.xml"), "<StartupData><Process");
        Assert.False(StartMeasures.Read(Sid, _folder).HasAny);
        // A number that is missing or in another unit is no measurement of nothing.
        Write(2, DateTime.UtcNow.AddMinutes(1), Process(@"C:\App\a.exe", 10, 10).Replace("Units=\"us\"", "Units=\"ms\""), """<Process Name="C:\App\b.exe" />""", Process(@"C:\App\c.exe", 10, 10));
        var read = StartMeasures.Read(Sid, _folder);
        Assert.Equal((null, null, StartImpact.Small), (read.Of(@"C:\App\a.exe", null, false), read.Of(@"C:\App\b.exe", null, false), read.Of(@"C:\App\c.exe", null, false)));
    }

    /// <summary>Without the mark at the start of the file too (forensic tools read it as plain UTF-16).</summary>
    [Fact]
    public void AFileWithoutAMarkIsRead()
    {
        File.WriteAllBytes(Path.Combine(_folder, $"{Sid}_StartupInfo1.xml"), Encoding.Unicode.GetBytes("<StartupData>" + Process(@"C:\App\app.exe", 10, 10) + "</StartupData>"));
        Assert.Equal(StartImpact.Small, StartMeasures.Read(Sid, _folder).Of(@"C:\App\app.exe", null, false));
    }
}
