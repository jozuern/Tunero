using System.IO.Pipes;
using System.Text;
using System.Text.RegularExpressions;
using Optimizer.Core.Apps;
using Optimizer.Core.Platform;

namespace Optimizer.Core.Tests;

/// <summary>
/// A script run as the signed-in user with its output read: here a client in this process sends what the script would, so
/// nothing is started.
/// </summary>
public sealed partial class UserRunTests
{
    private sealed class Lines : IProgress<string>
    {
        public List<string> All { get; } = [];
        public void Report(string value) => All.Add(value);
    }

    /// <summary>The script that would run, from the command line it would run with.</summary>
    private static string Decoded(string arguments) => Encoding.Unicode.GetString(Convert.FromBase64String(Base64().Match(arguments).Groups[1].Value));

    private static string NameIn(string arguments) => PipeName().Match(Decoded(arguments)).Value;

    /// <summary>Connects as the script does and sends <paramref name="lines"/>; {0} is the pipe's name.</summary>
    private static bool Send(string arguments, params string[] lines)
    {
        var name = NameIn(arguments);
        _ = Task.Run(() =>
        {
            using var pipe = new NamedPipeClientStream(".", name, PipeDirection.Out);
            pipe.Connect(5000);
            using var writer = new StreamWriter(pipe, new UTF8Encoding(false));
            foreach (var line in lines) writer.WriteLine(line.Replace("{0}", name, StringComparison.Ordinal));
        });
        return true;
    }

    [Fact]
    public async Task ItsLinesAndItsExitCodeComeBack()
    {
        var (lines, started) = (new Lines(), (File: "", Arguments: ""));
        var code = await UserRun.RunAsync((file, arguments) =>
        {
            started = (file, arguments);
            return Send(arguments, "Updating Scoop...", "Räuber ✓", "{0}7");
        }, "& 'C:\\Users\\a\\scoop.ps1' update", null, lines, null, CancellationToken.None);

        Assert.Equal(7, code);
        Assert.Equal(["Updating Scoop...", "Räuber ✓"], lines.All);
        // Both programs from the system folder, without a window; the script itself is inside.
        Assert.Equal(ProcessHardening.ResolveSystemTool("conhost.exe"), started.File);
        Assert.StartsWith($"--headless \"{PowerShellScript.ExePath}\" ", started.Arguments);
        Assert.Contains("& { & 'C:\\Users\\a\\scoop.ps1' update } *>&1", Decoded(started.Arguments), StringComparison.Ordinal);
    }

    /// <summary>No answer is no success: not started, never connected, ended without its code, or not ended in time.</summary>
    [Fact]
    public async Task WithoutAnEndThereIsNoExitCode()
    {
        var soon = TimeSpan.FromMilliseconds(200);
        Assert.Null(await UserRun.RunAsync((_, _) => false, "x", null, null, null, CancellationToken.None));
        Assert.Null(await UserRun.RunAsync((_, _) => true, "x", null, null, null, CancellationToken.None, soon));
        Assert.Null(await UserRun.RunAsync((_, a) => Send(a, "half of it"), "x", null, null, null, CancellationToken.None));

        var held = new TaskCompletionSource();
        Assert.Null(await UserRun.RunAsync((file, a) =>
        {
            var name = NameIn(a);
            _ = Task.Run(async () =>
            {
                await using var pipe = new NamedPipeClientStream(".", name, PipeDirection.Out);
                await pipe.ConnectAsync(5000);
                await held.Task;
            });
            return true;
        }, "x", null, null, soon, CancellationToken.None));
        held.SetResult();
    }

    [Fact]
    public void TheStoreSaysWhatBecameOfItsUpdates()
    {
        // As store.exe 22611.1401 prints it, with the lines the script adds.
        const string terminal = """{"schemaVersion":1,"command":"updates","type":"item","data":{"storeId":null,"packageId":"Microsoft.WindowsTerminal_8wekyb3d8bbwe","displayName":"Windows Terminal","publisher":"Microsoft Corporation","version":"1.24.10621.0","status":"Started"}}""";
        const string paint = """{"type":"item","data":{"packageId":"Microsoft.Paint_8wekyb3d8bbwe","displayName":"Paint","version":"1.0"}}""";
        const string noName = """{"type":"item","data":{"packageId":"Some.App_1","version":"1.0"}}""";
        static string Completed(int count, string status = "succeeded", string partial = "false") => $$$"""{"type":"completed","data":{"status":"{{{status}}}","count":{{{count}}},"partial":{{{partial}}},"operationStatus":"Started"}}""";
        static (string, string, string)? Of(params string[] lines) =>
            StoreUpdates.Read(lines) is { } run ? (string.Join(",", run.Updated), string.Join(",", run.Running), string.Join(",", run.Left)) : null;

        Assert.Equal("Windows Terminal", StoreUpdates.AppOf(terminal));
        Assert.Null(StoreUpdates.AppOf(Completed(1)));
        Assert.Equal(("", "", ""), Of(Completed(0)));
        Assert.Equal(("Windows Terminal", "Paint", "Some.App_1"), Of("", terminal, paint, noName, Completed(3),
            """{"type":"updated","id":"Microsoft.WindowsTerminal_8wekyb3d8bbwe"}""", """{"type":"running","id":"Microsoft.Paint_8wekyb3d8bbwe"}"""));
        // Some of the apps only, one it does not name, a failure, or something else: nobody knows.
        Assert.Null(Of(Completed(0, partial: "true")));
        Assert.Null(Of(terminal, Completed(2)));
        Assert.Null(Of(Completed(0, "failed"), "{broken", """{"type":5}""", """{"type":"completed","data":{"status":"succeeded","count":"3"}}""", "[1]"));
        Assert.Null(Of());
    }

    [GeneratedRegex("-EncodedCommand (\\S+)")]
    private static partial Regex Base64();

    [GeneratedRegex("Tunero-run-[0-9a-f]{32}")]
    private static partial Regex PipeName();
}
