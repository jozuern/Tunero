using System.IO;
using System.IO.Pipes;
using Optimizer.App.Services;

namespace Optimizer.App.Tests;

/// <summary>What a command line run prints when a pipe or a file takes it: all of it arrives, however slowly it is read.</summary>
public sealed class CliConsoleTests
{
    private static readonly TimeSpan Silence = TimeSpan.FromMilliseconds(300);

    /// <summary>A script that takes its time with each piece ("| ForEach-Object { ... }").</summary>
    private sealed class SlowReader : MemoryStream
    {
        public override void Write(byte[] buffer, int offset, int count)
        {
            Thread.Sleep(count / 600);
            base.Write(buffer, offset, count);
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            Thread.Sleep(buffer.Length / 600);
            base.Write(buffer);
        }
    }

    /// <summary>The whole list was in the pipe when the run ended, and the reader needs longer for it than any wait for silence: the end was cut off.</summary>
    [Fact]
    public void ASlowReaderGetsEverything()
    {
        var output = Enumerable.Range(0, 600_000).Select(i => (byte)i).ToArray();
        using var reader = new SlowReader();
        new OutputCopy(new MemoryStream(output), reader).Finish(Silence);
        Assert.Equal(output, reader.ToArray());
    }

    /// <summary>A program the run started can hold the pipe open: what was printed arrives, and the wait for more ends.</summary>
    [Fact]
    public void APipeThatStaysOpenDoesNotHoldTheRun()
    {
        using var write = new AnonymousPipeServerStream(PipeDirection.Out);
        using var read = new AnonymousPipeClientStream(PipeDirection.In, write.ClientSafePipeHandle);
        write.Write("printed"u8);
        var reader = new MemoryStream();
        var started = Environment.TickCount64;
        new OutputCopy(read, reader).Finish(Silence);
        Assert.InRange(Environment.TickCount64 - started, 250, 10_000);
        Assert.Equal("printed"u8.ToArray(), reader.ToArray());
    }

    /// <summary>"> NUL" takes the output like a file. It was printed in the window all the same.</summary>
    [Fact]
    public void AFileAPipeAndNulTakeTheOutput()
    {
        var folder = Optimizer.Core.Tests.TestFolders.Create("cli-output");
        try
        {
            using (var file = File.OpenHandle(Path.Combine(folder, "list.txt"), FileMode.Create, FileAccess.Write))
            using (var nul = File.OpenHandle("NUL", FileMode.Open, FileAccess.Write, FileShare.ReadWrite))
            using (var pipe = new AnonymousPipeServerStream(PipeDirection.Out))
            {
                Assert.True(CliConsole.Takes(file.DangerousGetHandle()));
                Assert.True(CliConsole.Takes(nul.DangerousGetHandle()));
                Assert.True(CliConsole.Takes(pipe.SafePipeHandle.DangerousGetHandle()));
            }
            Assert.False(CliConsole.Takes(IntPtr.Zero));
            Assert.False(CliConsole.Takes(new IntPtr(-1)));
        }
        finally
        {
            Optimizer.Core.Tests.TestFolders.Delete(folder);
        }
    }
}
