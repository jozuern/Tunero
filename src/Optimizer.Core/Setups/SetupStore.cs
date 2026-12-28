using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Optimizer.Core.Backup;
using Optimizer.Core.History;
using Optimizer.Core.Logging;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Setups;

/// <summary>
/// The setups in the data folder ("setups", one file each), shared by every account like the folder itself. They go through
/// the same door as the backups: written with Administrators as owner, and one that somebody else put there is not read,
/// because the elevated app applies what a setup says. Nothing here changes a setting of Windows.
/// </summary>
/// <param name="appVersion">For the files, as in an export.</param>
public sealed class SetupStore(BackupStore store, TweakCatalog catalog, string appVersion = "", string windowsBuild = "")
{
    public const string FolderName = "setups";

    /// <summary>The file of a setup carries a hash of its name: a name can hold what a file name cannot ("CON", "a/b").</summary>
    private static string FileOf(string name) =>
        $@"{FolderName}\{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(name.ToUpperInvariant())))[..16]}.json";

    /// <summary>Every setup, by name. A file that cannot be read is left out and stays where it is.</summary>
    public IReadOnlyList<Setup> All() => store.StateNames(FolderName).Select(Read).OfType<Setup>().OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

    public Setup? Get(string name) => Setup.CleanName(name) is { } clean ? Read(FileOf(clean)) : null;

    private Setup? Read(string file)
    {
        try
        {
            if (store.ReadState(file) is not { } text) return null;
            if (ChangeTransfer.Parse(text) is { Setup: { } name } read && Setup.CleanName(name) is not null) return Setup.FromFile(read, name);
            Log.Warn("setups", $"{file} is no setup this version can read");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn("setups", $"{file} not read: {ex.Message}");
        }
        return null;
    }

    /// <summary>Writes a setup; one of the same name is replaced. Returns it as it is stored.</summary>
    /// <exception cref="ArgumentException">Its name has nothing that can be seen.</exception>
    public Setup Save(Setup setup)
    {
        var stored = setup with { Name = Setup.CleanName(setup.Name) ?? throw new ArgumentException("A setup needs a name", nameof(setup)) };
        store.SaveState(FileOf(stored.Name), ChangeTransfer.Serialize(stored.ToFile(catalog, appVersion, windowsBuild)));
        return stored;
    }

    /// <summary>Deletes a setup. What it turned on stays on, and the next switch to another setup still takes it back.</summary>
    public void Delete(string name)
    {
        if (Setup.CleanName(name) is not { } clean) return;
        store.ClearState(FileOf(clean));
        if (Setup.SameName(Current, clean)) NoteCurrent(store, null);
    }

    /// <summary>Gives a setup another name; false when there is one with that name already, or none to rename.</summary>
    public bool Rename(string name, string newName)
    {
        if (Get(name) is not { } setup || Setup.CleanName(newName) is not { } wanted) return false;
        var sameFile = Setup.SameName(setup.Name, wanted);
        if (!sameFile && Get(wanted) is not null) return false;
        var current = Setup.SameName(Current, setup.Name);
        Save(setup with { Name = wanted });
        if (!sameFile) store.ClearState(FileOf(setup.Name));
        if (current) NoteCurrent(store, wanted);
        return true;
    }

    /// <summary><paramref name="wish"/>, with a number behind it while a setup of that name exists ("Play 2"): for an import and a copy.</summary>
    public string FreeName(string wish)
    {
        var clean = Setup.CleanName(wish) ?? "1";
        var name = clean;
        for (var n = 2; Get(name) is not null; n++)
        {
            var tail = $" {n}";
            name = clean[..Math.Min(clean.Length, Setup.MaxNameLength - tail.Length)] + tail;
        }
        return name;
    }

    // ---------------- the one switched to last ----------------

    private sealed record CurrentSetup(string Name);

    private static string CurrentFile(BackupStore store) => $"setup-current-{HistoryRecorder.AccountOf(store.UserSid) ?? "pc"}.json";

    /// <summary>
    /// The setup this account switched to last; null before the first switch and after Undo all. What is on can differ since:
    /// <see cref="SetupPlan"/> says by how much.
    /// </summary>
    public string? Current => CurrentOf(store);

    private static string? CurrentOf(BackupStore store)
    {
        try
        {
            return store.ReadState(CurrentFile(store)) is { } json ? JsonSerializer.Deserialize<CurrentSetup>(json)?.Name : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Warn("setups", $"the current setup is not known: {ex.Message}");
            return null;
        }
    }

    /// <summary>A switch to <paramref name="name"/> began: another setup is no longer the one in use.</summary>
    internal static void NoteLeft(BackupStore store, string name)
    {
        if (CurrentOf(store) is { } before && !Setup.SameName(before, name)) NoteCurrent(store, null);
    }

    internal static void NoteCurrent(BackupStore store, string? name)
    {
        try
        {
            if (name is null) store.ClearState(CurrentFile(store));
            else store.SaveState(CurrentFile(store), JsonSerializer.Serialize(new CurrentSetup(name)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Only which name the list shows as chosen: the changes themselves are in their backups.
            Log.Warn("setups", $"the current setup was not noted: {ex.Message}");
        }
    }
}
