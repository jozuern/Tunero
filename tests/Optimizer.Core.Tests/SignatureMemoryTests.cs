using System.Runtime.InteropServices;
using Optimizer.Core.Startup;

namespace Optimizer.Core.Tests;

public class SignatureMemoryTests
{
    private static readonly DateTime Now = new(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);
    private const string Build = "26300.9550";

    private static readonly SignatureInfo Windows = new(SignatureStatus.Signed, "Microsoft Windows", true, true);
    private static readonly SignatureInfo Vendor = new(SignatureStatus.Signed, "Contoso Ltd", false, false, "ABCDEF0123");

    [Fact]
    public void ResultsComeBackUnchangedInTheNextSession()
    {
        var memory = new SignatureMemory();
        memory.Add(@"C:\Windows\System32\a.dll|1:2:3", Windows, Now);
        memory.Add(@"C:\Program Files\Contoso\b.exe|1:4:5", Vendor, Now);
        memory.Add(@"C:\x\plain.ps1|1:6:7", new SignatureInfo(SignatureStatus.Unsigned, null, false), Now);
        Assert.True(memory.Changed);

        var text = memory.Serialize(Build, Now);
        Assert.False(memory.Changed);
        var next = SignatureMemory.Parse(text, Build, Now.AddDays(1));

        Assert.Equal(3, next.Count);
        Assert.True(next.TryGet(@"C:\Windows\System32\a.dll|1:2:3", Now.AddDays(1), out var a));
        Assert.Equal(Windows, a);
        Assert.True(a.IsMicrosoft);
        Assert.True(next.TryGet(@"c:\program files\contoso\B.EXE|1:4:5", Now.AddDays(1), out var b));
        Assert.Equal(Vendor, b);
        Assert.True(next.TryGet(@"C:\x\plain.ps1|1:6:7", Now.AddDays(1), out var c));
        Assert.Equal(SignatureStatus.Unsigned, c.Status);
    }

    [Fact]
    public void AnotherWindowsBuildDropsEveryResult()
    {
        var memory = new SignatureMemory();
        memory.Add("a|1", Windows, Now);
        Assert.Equal(0, SignatureMemory.Parse(memory.Serialize(Build, Now), "26300.9551", Now).Count);
    }

    [Fact]
    public void ResultsExpireAfterThirtyDays()
    {
        var memory = new SignatureMemory();
        memory.Add("a|1", Windows, Now);
        var text = memory.Serialize(Build, Now);
        Assert.Equal(1, SignatureMemory.Parse(text, Build, Now + SignatureMemory.MaxAge - TimeSpan.FromMinutes(1)).Count);
        Assert.Equal(0, SignatureMemory.Parse(text, Build, Now + SignatureMemory.MaxAge).Count);
        Assert.False(memory.TryGet("a|1", Now + SignatureMemory.MaxAge, out _));
        // A result dated in the future (a clock set back) is not trusted either.
        Assert.Equal(0, SignatureMemory.Parse(text, Build, Now.AddMinutes(-1)).Count);
    }

    [Fact]
    public void ErrorsAndValuesThatWouldBreakALineAreNotKept()
    {
        var memory = new SignatureMemory();
        memory.Add("a|1", new SignatureInfo(SignatureStatus.Error, null, false), Now);
        memory.Add("b|1", new SignatureInfo(SignatureStatus.Signed, "Evil\tMicrosoft Windows", false, true), Now);
        memory.Add("c\n|1", Windows, Now);
        Assert.Equal(0, memory.Count);
        Assert.False(memory.Changed);
    }

    [Theory]
    [InlineData("")]
    [InlineData("something else\n26300.9550\n")]
    [InlineData("tunero-signatures 1\n26300.9550\na|1\tSigned\tMicrosoft Windows\t1\t1\t\n")]
    [InlineData("tunero-signatures 1\n26300.9550\na|1\tError\t\t0\t\t\t{T}\n")]
    [InlineData("tunero-signatures 1\n26300.9550\na|1\tSigned\tMicrosoft Windows\t2\t1\t\t{T}\n")]
    [InlineData("tunero-signatures 1\n26300.9550\na|1\t99\tMicrosoft Windows\t1\t1\t\t{T}\n")]
    [InlineData("tunero-signatures 1\n26300.9550\na|1\tSigned\tMicrosoft Windows\t1\t1\t\tsoon\n")]
    public void DamagedFilesAndLinesAreIgnored(string text)
    {
        Assert.Equal(0, SignatureMemory.Parse(text.Replace("{T}", Now.AddHours(-1).Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture)), Build, Now).Count);
        // The same line with every field right is read.
        var good = $"tunero-signatures 1\n26300.9550\na|1\tSigned\tMicrosoft Windows\t1\t1\t\t{Now.AddHours(-1).Ticks}\n";
        Assert.Equal(1, SignatureMemory.Parse(good, Build, Now).Count);
    }

    [Fact]
    public void TheKeyChangesWhenTheFileIsWrittenEvenWithAllItsTimesPutBack()
    {
        var file = Path.Combine(Path.GetTempPath(), $"tunero-signature-key-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(file, new byte[64]);
            var before = SignatureVerifier.KeyOf(file);
            Assert.NotNull(before);
            _ = File.ReadAllBytes(file);
            Assert.Equal(before, SignatureVerifier.KeyOf(file));

            // Same size, and every time (the change time too) set back as a program hiding a change would: only the change
            // journal number tells the two versions apart.
            using (var stream = File.Open(file, FileMode.Open, FileAccess.ReadWrite))
            {
                Assert.True(GetFileInformationByHandleEx(stream.SafeFileHandle, 0, out var times, (uint)Marshal.SizeOf<FileBasicInfo>()));
                stream.WriteByte(1);
                stream.Flush();
                Assert.True(SetFileInformationByHandle(stream.SafeFileHandle, 0, ref times, (uint)Marshal.SizeOf<FileBasicInfo>()));
            }
            var after = SignatureVerifier.KeyOf(file);

            Assert.NotNull(after);
            Assert.NotEqual(before.Value.Key, after.Value.Key);
            // The temp folder's drive keeps a change journal on every Windows 11 system drive.
            Assert.NotEqual(0, after.Value.Usn);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileBasicInfo
    {
        public long CreationTime, LastAccessTime, LastWriteTime, ChangeTime;
        public uint FileAttributes;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandleEx(Microsoft.Win32.SafeHandles.SafeFileHandle handle, int infoClass, out FileBasicInfo info, uint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle handle, int infoClass, ref FileBasicInfo info, uint size);
}
