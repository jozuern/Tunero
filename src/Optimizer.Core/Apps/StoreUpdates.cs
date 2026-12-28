using System.Text.Json;

namespace Optimizer.Core.Apps;

/// <summary>What the Microsoft Store did with the updates that were waiting, by the names of the apps.</summary>
/// <param name="Running">Not updated because the app was running: Windows refuses that, and does not try again by itself.</param>
/// <param name="Left">Not finished when the wait ended.</param>
public sealed record StoreRun(IReadOnlyList<string> Updated, IReadOnlyList<string> Running, IReadOnlyList<string> Left);

/// <summary>
/// Has the Microsoft Store's own command line (store.exe, part of the Store since 2026) install the updates that are waiting. It
/// runs as the signed-in user, whose apps these are, and only starts them: the script then watches the versions.
/// </summary>
public static class StoreUpdates
{
    /// <summary>The script ends by itself after 15 minutes at most; this is for one that hangs.</summary>
    public static readonly TimeSpan Limit = TimeSpan.FromMinutes(20);

    /// <summary><see cref="Script"/>'s exit code when Windows has no internet connection.</summary>
    public const int Offline = 1222;

    /// <summary>
    /// For <see cref="Platform.UserRun"/>: the alias Windows puts into the user's profile, and nothing on a PC without it. Without
    /// internet store.exe reports success and 0 updates (seen with 22611.1401), so Windows is asked first whether there is any
    /// (its Network List Manager, which sends nothing). An app is updated when its version is another one: store.exe can name it as
    /// waiting for some seconds longer. The wait ends 3 minutes after the last app, or after 1 when all that is left is running.
    /// </summary>
    public const string Script = """
        $store = Join-Path $env:LOCALAPPDATA 'Microsoft\WindowsApps\store.exe'
        $network = [Activator]::CreateInstance([Type]::GetTypeFromCLSID('DCB00C01-570F-4A9B-8D69-199FDBA5723B'))
        if (-not (Test-Path -LiteralPath $store)) { $global:LASTEXITCODE = 1 }
        elseif (-not $network.IsConnectedToInternet) { $global:LASTEXITCODE = 1222 }
        else {
            $left = @{}
            & $store updates --apply --format jsonl | ForEach-Object {
                $_
                try { $said = $_ | ConvertFrom-Json } catch { $said = $null }
                if ($said.type -eq 'item' -and $said.data.packageId) { $left[$said.data.packageId] = [string]$said.data.version }
            }
            $running = @()
            $all = [Diagnostics.Stopwatch]::StartNew()
            $quiet = [Diagnostics.Stopwatch]::StartNew()
            while ($left.Count -gt 0 -and $all.Elapsed.TotalMinutes -lt 15 -and $quiet.Elapsed.TotalMinutes -lt $(if ($running.Count -eq $left.Count) { 1 } else { 3 })) {
                Start-Sleep -Seconds 3
                $running = @()
                $programs = @(Get-Process | ForEach-Object { $_.Path })
                foreach ($id in @($left.Keys)) {
                    $app = Get-AppxPackage -Name ($id -replace '_[^_]*$') | Where-Object { $_.PackageFamilyName -eq $id } | Select-Object -First 1
                    if (-not $app) { continue }
                    if ([string]$app.Version -ne $left[$id]) {
                        @{ type = 'updated'; id = $id } | ConvertTo-Json -Compress
                        $left.Remove($id)
                        $quiet.Restart()
                    }
                    elseif ($programs | Where-Object { $_ -and $_.StartsWith($app.InstallLocation + '\', 'OrdinalIgnoreCase') }) { $running += $id }
                }
            }
            $running | ForEach-Object { @{ type = 'running'; id = $_ } | ConvertTo-Json -Compress }
        }
        """;

    /// <summary>The name of the app a line of the Store names, "Windows Terminal"; null for any other line.</summary>
    public static string? AppOf(string line) => Item(line)?.Name;

    /// <summary>
    /// What became of the updates. Null when nobody knows: the Store failed, could ask about some of the apps only, or counts more
    /// than it names.
    /// </summary>
    public static StoreRun? Read(IEnumerable<string> lines)
    {
        int? count = null;
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        HashSet<string> updated = new(StringComparer.OrdinalIgnoreCase), running = new(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines)
        {
            if (Item(line) is var (id, name)) names[id] = name;
            else if (Parse(line) is { } said)
                switch (Text(said, "type"))
                {
                    case "updated" when Text(said, "id") is { } done: updated.Add(done); break;
                    case "running" when Text(said, "id") is { } busy: running.Add(busy); break;
                    // {"type":"completed","data":{"status":"succeeded","count":3,"partial":false}}
                    case "completed" when Data(said) is { } data && Text(data, "status") == "succeeded"
                        && !(data.TryGetProperty("partial", out var partial) && partial.ValueKind == JsonValueKind.True)
                        && data.TryGetProperty("count", out var n) && n.ValueKind == JsonValueKind.Number && n.TryGetInt32(out var found) && found >= 0:
                        count = found;
                        break;
                }
        }
        if (count is null || count > names.Count) return null;
        List<string> Of(Func<string, bool> which) => [.. names.Where(a => which(a.Key)).Select(a => a.Value).Distinct().Order(StringComparer.CurrentCultureIgnoreCase)];
        return new(Of(updated.Contains), Of(id => running.Contains(id) && !updated.Contains(id)), Of(id => !running.Contains(id) && !updated.Contains(id)));
    }

    private static (string Id, string Name)? Item(string line) =>
        Parse(line) is { } said && Text(said, "type") == "item" && Data(said) is { } data && Text(data, "packageId") is { Length: > 0 } id
            ? (id, Text(data, "displayName") is { Length: > 0 } name ? name : id) : null;

    private static JsonElement? Parse(string line)
    {
        if (!line.StartsWith('{')) return null;
        try
        {
            using var doc = JsonDocument.Parse(line);
            return doc.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static JsonElement? Data(JsonElement of) => of.TryGetProperty("data", out var v) && v.ValueKind == JsonValueKind.Object ? v : null;

    private static string? Text(JsonElement of, string name) => of.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
