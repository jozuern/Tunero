using Optimizer.Core.Media;

namespace Optimizer.Core.Tests;

/// <summary>What an own ISO adds to Windows under sources\$OEM$: every file is named, and what Windows would start by itself comes first.</summary>
public sealed class IsoAdditionsTests : IDisposable
{
    private readonly string _root = TestFolders.Create("iso-additions");

    public void Dispose() => TestFolders.Delete(_root);

    private void Put(string file)
    {
        var path = Path.Combine(_root, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "x");
    }

    [Fact]
    public void ScriptsComeFirstAndWhatEveryBuildRemovesIsLeftOut()
    {
        Assert.Empty(IsoAdditions.Read(_root));
        foreach (var file in new[]
                 {
                     @"setup.exe", @"sources\install.wim", @"sources\setup.cmd",
                     @"sources\$OEM$\$1\Drivers\lan.inf", @"sources\$OEM$\$$\Setup\Scripts\SetupComplete.cmd", @"sources\$OEM$\$$\Setup\Scripts\payload.exe",
                     @"sources\$OEM$\$1\Apps\setup.exe",
                     // Removed by every build: not worth a line.
                     @"sources\$OEM$\$$\Panther\unattend.xml", @"sources\$OEM$\$$\Setup\Tunero\Tunero.exe",
                 }) Put(file);

        Assert.Equal(
            [
                new IsoAddition(@"sources\$OEM$\$$\Setup\Scripts\payload.exe", true), new IsoAddition(@"sources\$OEM$\$$\Setup\Scripts\SetupComplete.cmd", true),
                new IsoAddition(@"sources\$OEM$\$1\Apps\setup.exe", false), new IsoAddition(@"sources\$OEM$\$1\Drivers\lan.inf", false),
            ], IsoAdditions.Read(_root));
        // The page gets them with the images.
        Assert.Equal(4, IsoReader.ReadInfo(_root).Additions!.Count);
    }

    [Theory]
    [InlineData(@"sources\$OEM$\$1\x.CMD", true)]
    [InlineData(@"sources\$OEM$\$1\x.ps1", true)]
    [InlineData(@"sources\$OEM$\$1\x.vbs", true)]
    // Windows drops a dot or a space at the end when the file is copied.
    [InlineData(@"sources\$OEM$\$1\x.cmd.", true)]
    [InlineData(@"sources\$OEM$\$1\ProgramData\Microsoft\Windows\Start Menu\Programs\StartUp\agent.exe", true)]
    [InlineData(@"sources\$OEM$\$$\System32\Tasks\Agent", true)]
    [InlineData(@"sources\$OEM$\$$\setup\scripts\tool.exe", true)]
    [InlineData(@"sources\$OEM$\$1\Drivers\driver.sys", false)]
    [InlineData(@"sources\$OEM$\$1\cmd\readme.txt", false)]
    public void WhatWindowsStartsByItselfCountsAsAScript(string path, bool expected) => Assert.Equal(expected, IsoAdditions.IsScript(path));

    [Theory]
    [InlineData(@"sources\$OEM$\$$\Setup\Scripts\SetupComplete.cmd", @"C:\Windows\Setup\Scripts\SetupComplete.cmd")]
    [InlineData(@"sources\$OEM$\$1\Tools\a.ps1", @"C:\Tools\a.ps1")]
    [InlineData(@"sources\$OEM$\d\Data\a.txt", @"D:\Data\a.txt")]
    [InlineData(@"sources\$OEM$\$Progs\a.txt", @"sources\$OEM$\$Progs\a.txt")]
    public void TheListNamesThePlaceOnTheNewPc(string path, string target) => Assert.Equal(target, new IsoAddition(path, false).Target);
}
