using System.Text.Json;

namespace Optimizer.Core.Apps;

/// <summary>
/// Asks the Microsoft Store's own command line (store.exe, part of the Store since 2026) how many apps have an update waiting. It
/// only looks: nothing is installed. It runs as the signed-in user, whose apps these are.
/// </summary>
public static class StoreUpdates
{
    /// <summary>How long the Store may take to answer.</summary>
    public static readonly TimeSpan Limit = TimeSpan.FromMinutes(1);

    /// <summary><see cref="Script"/>'s exit code when Windows has no internet connection.</summary>
    public const int Offline = 1222;

    /// <summary>
    /// For <see cref="Platform.UserRun"/>: the alias Windows puts into the user's profile, and nothing on a PC without it. Without
    /// internet store.exe reports success and 0 updates (seen with 22611.1401), so Windows is asked first whether there is any
    /// (its Network List Manager, which sends nothing).
    /// </summary>
    public const string Script = """
        $store = Join-Path $env:LOCALAPPDATA 'Microsoft\WindowsApps\store.exe'
        $network = [Activator]::CreateInstance([Type]::GetTypeFromCLSID('DCB00C01-570F-4A9B-8D69-199FDBA5723B'))
        if (-not (Test-Path -LiteralPath $store)) { $global:LASTEXITCODE = 1 }
        elseif (-not $network.IsConnectedToInternet) { $global:LASTEXITCODE = 1222 }
        else { & $store updates --format jsonl }
        """;

    /// <summary>
    /// The number in its last line, {"type":"completed","data":{"status":"succeeded","count":3,"partial":false}}. Null for
    /// anything else, also when it could ask about some of the apps only: then nobody knows.
    /// </summary>
    public static int? CountOf(IEnumerable<string> lines)
    {
        int? count = null;
        foreach (var line in lines.Where(l => l.StartsWith('{')))
        {
            try
            {
                using var doc = JsonDocument.Parse(line);
                if (doc.RootElement is { ValueKind: JsonValueKind.Object } root && Text(root, "type") == "completed" && root.TryGetProperty("data", out var data)
                    && data.ValueKind == JsonValueKind.Object && Text(data, "status") == "succeeded"
                    && !(data.TryGetProperty("partial", out var partial) && partial.ValueKind == JsonValueKind.True)
                    && data.TryGetProperty("count", out var n) && n.TryGetInt32(out var found) && found >= 0) count = found;
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException)
            {
                // A line of another kind: the last one decides.
            }
        }
        return count;

        static string? Text(JsonElement of, string name) => of.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    }
}
