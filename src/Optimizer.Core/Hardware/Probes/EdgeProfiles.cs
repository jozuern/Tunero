using System.Text.Json;
using Optimizer.Core.Platform;

namespace Optimizer.Core.Hardware.Probes;

/// <summary>
/// Whether a profile of Microsoft Edge is signed in with a personal Microsoft account. Microsoft's policy pages list part
/// of the Edge policies as not applying to such a profile, so the policy is set and Edge still shows what it turns off.
/// <para>
/// Edge keeps its profiles in "Local State" of its user data folder. Microsoft does not document that file, so the
/// answer counts only when three fields agree: the account type, the consumer account id (cid) and the tenant, which only
/// work and school accounts have. Anything else is unknown, and unknown shows nothing. No name, address or id leaves
/// this class, neither to the log nor to the profile of the PC.
/// </para>
/// </summary>
public static class EdgeProfiles
{
    /// <summary>Edge writes well under one megabyte; a larger file is not read.</summary>
    private const long MaxBytes = 16L << 20;

    /// <summary>The tenant all personal Microsoft accounts share, as Microsoft's identity platform documents it.</summary>
    private const string ConsumerTenant = "9188040d-6c67-4c5b-b112-36a304b66dad";

    private const int NoAccount = 0, PersonalAccount = 1;

    /// <param name="userSid">The signed-in user, not the account this app runs as.</param>
    public static bool? HasMicrosoftAccount(string? userSid)
    {
        if (userSid is null || Reg.HklmString($@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\{userSid}", "ProfileImagePath") is not { } profile) return null;
        return Read(Path.Combine(profile, @"AppData\Local\Microsoft\Edge\User Data\Local State"));
    }

    /// <summary>Null when the file is missing, is a link, cannot be read or does not look as expected.</summary>
    internal static bool? Read(string file)
    {
        var info = new FileInfo(file);
        if (!info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0 || info.Length > MaxBytes) return null;
        // Edge replaces the file while it runs.
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        try
        {
            using var json = JsonDocument.Parse(stream);
            return Parse(json.RootElement);
        }
        catch (JsonException)
        {
            return null; // the message would quote the file
        }
    }

    /// <summary>True: at least one profile has a personal account. False: every profile is known to have none. Else null.</summary>
    internal static bool? Parse(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("profile", out var profile) || profile.ValueKind != JsonValueKind.Object
            || !profile.TryGetProperty("info_cache", out var cache) || cache.ValueKind != JsonValueKind.Object) return null;
        var profiles = cache.EnumerateObject().Select(p => IsPersonal(p.Value)).ToList();
        return profiles.Contains(true) ? true : profiles.Count > 0 && profiles.TrueForAll(p => p == false) ? false : null;
    }

    private static bool? IsPersonal(JsonElement profile)
    {
        if (profile.ValueKind != JsonValueKind.Object || !profile.TryGetProperty("edge_account_type", out var t) || !t.TryGetInt32OrNull(out var type)) return null;
        if (type == NoAccount) return false;
        var tenant = Text(profile, "edge_account_tenant_id");
        var consumer = Text(profile, "edge_account_cid").Length > 0 && (tenant.Length == 0 || tenant.Equals(ConsumerTenant, StringComparison.OrdinalIgnoreCase));
        if (type == PersonalAccount && consumer) return true;
        return type != PersonalAccount && !consumer && tenant.Length > 0 ? false : null;
    }

    private static string Text(JsonElement profile, string name) =>
        profile.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    /// <summary><see cref="JsonElement.TryGetInt32"/> throws for a value that is not a number.</summary>
    private static bool TryGetInt32OrNull(this JsonElement e, out int value)
    {
        value = 0;
        return e.ValueKind == JsonValueKind.Number && e.TryGetInt32(out value);
    }
}
