using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

namespace Optimizer.Core.Platform;

/// <summary>
/// Runs a script as the signed-in user, never elevated and without a window, and reads what it prints line by line: for the
/// package managers that belong to the user's account (Scoop, winget for the user's own programs, the Store). A program that is
/// started for another user has no output to read here, so the script sends it through a pipe that only that user and this
/// process can open. What comes back is text to show, and an exit code; nothing of it is run.
/// </summary>
public static class UserRun
{
    /// <summary>How long the script may take until it connects; after that nothing was started.</summary>
    internal static readonly TimeSpan StartLimit = TimeSpan.FromSeconds(30);

    /// <param name="open">Starts a program as the signed-in user (<see cref="DeElevatedLauncher.Open"/>); false when it could not.</param>
    /// <param name="script">PowerShell. Its exit code is the one of the last program it ran.</param>
    /// <param name="userSid">The signed-in user; null: this process's own account.</param>
    /// <param name="limit">Null for an update or an install: ended in the middle, it can leave a program half updated.</param>
    /// <returns>The exit code; null when the script did not start, did not end in time or ended without one.</returns>
    public static async Task<int?> RunAsync(Func<string, string, bool> open, string script, string? userSid, IProgress<string>? lines, TimeSpan? limit, CancellationToken ct, TimeSpan? startLimit = null)
    {
        var name = $"Tunero-run-{Guid.NewGuid():N}";
        using var pipe = Pipe(name, userSid);
        // conhost --headless: a console without a window. With -WindowStyle Hidden one flashes up, and stays with Windows Terminal.
        if (!open(ProcessHardening.ResolveSystemTool("conhost.exe"), $"--headless \"{PowerShellScript.ExePath}\" {PowerShellScript.Encoded(Sending(name, script))}")) return null;
        try
        {
            using var starting = CancellationTokenSource.CreateLinkedTokenSource(ct);
            starting.CancelAfter(startLimit ?? StartLimit);
            await pipe.WaitForConnectionAsync(starting.Token);
            using var running = CancellationTokenSource.CreateLinkedTokenSource(ct);
            if (limit is { } most) running.CancelAfter(most);
            using var reader = new StreamReader(pipe, new UTF8Encoding(false));
            int? code = null;
            while (await reader.ReadLineAsync(running.Token) is { } line)
            {
                if (line.StartsWith(name, StringComparison.Ordinal)) code = int.TryParse(line.AsSpan(name.Length), out var c) ? c : null;
                else lines?.Report(line);
            }
            Logging.Log.Info("launcher", "run as the user ended", new { code });
            return code;
        }
        catch (Exception ex) when (ex is IOException || ex is OperationCanceledException && !ct.IsCancellationRequested)
        {
            Logging.Log.Warn("launcher", $"run as the user without an end: {ex.Message}");
            return null;
        }
    }

    /// <summary>The script with its output, errors and Write-Host too, going into the pipe, and at the end its exit code after the pipe's name.</summary>
    internal static string Sending(string name, string script) => $$"""
        $pipe = New-Object System.IO.Pipes.NamedPipeClientStream '.', '{{name}}', 'Out'
        $pipe.Connect(10000)
        $out = New-Object System.IO.StreamWriter $pipe, (New-Object System.Text.UTF8Encoding $false)
        $out.AutoFlush = $true
        [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding $false
        $ProgressPreference = 'SilentlyContinue'
        $global:LASTEXITCODE = 0
        try {
            & { {{script}} } *>&1 | ForEach-Object { $out.WriteLine([string]$_) }
            $out.WriteLine('{{name}}' + $LASTEXITCODE)
        }
        catch {
            $out.WriteLine([string]$_)
            $out.WriteLine('{{name}}1')
        }
        finally { $out.Dispose() }
        """;

    /// <summary>One client, and only this account and the user's may open it.</summary>
    private static NamedPipeServerStream Pipe(string name, string? userSid)
    {
        using var self = WindowsIdentity.GetCurrent();
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(self.User!, PipeAccessRights.FullControl, AccessControlType.Allow));
        if (userSid is not null) security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(userSid), PipeAccessRights.ReadWrite, AccessControlType.Allow));
        return NamedPipeServerStreamAcl.Create(name, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance, 0, 0, security);
    }
}
